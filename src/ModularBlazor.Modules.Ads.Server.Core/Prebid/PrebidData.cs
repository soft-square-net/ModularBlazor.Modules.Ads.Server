using System.Globalization;
using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.Prebid;

/// <summary>
/// The Prebid Floors module's data (schema v2) for one pricing tier: the same floor table the GAM sync writes, so
/// Prebid never drops a bid GAM would take (same values, same USD net CPM). Pure, so the rules are unit tested.
/// </summary>
public static class FloorsData
{
    public const string Delimiter = "|";

    /// <summary>The floors a viewer of <paramref name="tier"/> gets; a tier with no floors gets the default tier's.</summary>
    public static JsonObject Build(AdsSettings settings, string tier, int version)
    {
        var rules = settings.Floors.Where(f => f.Tier == tier).ToList();
        if (rules.Count == 0) rules = [.. settings.Floors.Where(f => f.Tier == settings.DefaultTier)];

        var values = new JsonObject();
        foreach (var rule in rules.OrderBy(r => r.Format).ThenBy(r => r.Size).ThenBy(r => r.Device))
        {
            var key = string.Join(Delimiter, rule.Format == FloorFormats.Video ? "video" : "banner",
                rule.Size, rule.Device == FloorDevices.Any ? "*" : rule.Device);
            values[key] = rule.CpmUsd;
        }

        return new JsonObject
        {
            ["floorProvider"] = "ads-server",
            ["currency"] = "USD",
            ["schemaVersion"] = 2,
            ["modelGroups"] = new JsonArray
            {
                new JsonObject
                {
                    ["modelVersion"] = $"v{version}-{tier}",
                    ["schema"] = new JsonObject
                    {
                        ["delimiter"] = Delimiter,
                        ["fields"] = new JsonArray("mediaType", "size", "deviceType")
                    },
                    ["values"] = values,
                    ["default"] = rules.Count == 0 ? 0m : rules.Min(r => r.CpmUsd)
                }
            }
        };
    }
}

/// <summary>Prebid's <c>conversionRateFile</c>: USD is the auction currency, so every rate is to and from USD.</summary>
public static class CurrencyFile
{
    public static JsonObject Build(PrebidSettings prebid, DateTimeOffset now)
    {
        var fromUsd = new JsonObject();
        var toUsd = new JsonObject();
        foreach (var rate in prebid.Rates.OrderBy(r => r.Currency, StringComparer.Ordinal))
        {
            fromUsd[rate.Currency] = rate.PerUsd;
            toUsd[rate.Currency] = new JsonObject { ["USD"] = decimal.Round(1m / rate.PerUsd, 8) };
        }
        var conversion = new JsonObject { ["USD"] = fromUsd };
        foreach (var (currency, node) in toUsd) conversion[currency] = node!.DeepClone();
        return new JsonObject
        {
            ["dataAsOf"] = now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["generatedAt"] = now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            ["conversions"] = conversion
        };
    }
}

/// <summary>
/// The GAM line items the winning bids need (a dry run: the plan, not the creation). Prebid sets <c>hb_pb</c> to the
/// bid rounded down to the price bucket's step, and one line item matches each value. GAM takes
/// <see cref="MaxPerOrder"/> line items per order, so a plan with more spans several orders.
/// </summary>
public sealed record LineItemPlan(int TotalLineItems, IReadOnlyList<PlannedOrder> Orders, IReadOnlyList<string> Sizes, IReadOnlyList<string> Problems,
    IReadOnlyList<PlannedDeal>? Deals = null);

/// <summary>
/// A deal's line item. An SSP deal matches the key-value <see cref="KeyValue"/> (<c>hb_deal_&lt;bidder&gt;</c> = the deal id) at the
/// deal's price. A direct deal is made in GAM; it is listed so its slots stay free of house campaigns.
/// </summary>
public sealed record PlannedDeal(string Name, string Kind, string? KeyValue, string DealId, decimal CpmUsd, int Priority, string Targets);

public sealed record PlannedOrder(string Name, decimal FirstCpm, decimal LastCpm, int LineItems);

public static class LineItemPlanner
{
    public const int MaxPerOrder = 450;
    public const string NamePrefix = "ads-server: prebid ";

    public static LineItemPlan Plan(AdsSettings settings)
    {
        var problems = new List<string>();
        var prices = PricePoints(settings.Prebid).ToList();
        var sizes = settings.Slots.SelectMany(s => s.Sizes).SelectMany(z => z.Sizes).Select(a => a.ToString()).Distinct().Order().ToList();
        if (sizes.Count == 0) problems.Add("No slot sizes: the creatives have no sizes to match.");
        if (!settings.Prebid.Enabled) problems.Add("Header bidding is off; this is what it would need.");

        var orders = new List<PlannedOrder>();
        for (var i = 0; i * MaxPerOrder < prices.Count; i++)
        {
            var chunk = prices.Skip(i * MaxPerOrder).Take(MaxPerOrder).ToList();
            orders.Add(new PlannedOrder($"{NamePrefix}{i + 1}", chunk[0], chunk[^1], chunk.Count));
        }
        if (orders.Count > 1)
            problems.Add($"{prices.Count} line items need {orders.Count} orders (GAM takes {MaxPerOrder} per order); coarser buckets would fit one.");
        var deals = PlanDeals(settings.Prebid, problems);
        return new LineItemPlan(prices.Count + deals.Count(d => d.Kind == DealKinds.Ssp), orders, sizes, problems, deals);
    }

    /// <summary>Priority of the deal line items: above the price-priority ones (<see cref="PrebidPriority"/>) so a deal bid wins first.</summary>
    public const int DealPriority = 10;
    public const int DirectPriority = 6;
    public const int PrebidPriority = 12;

    /// <summary>The line items the deals need: SSP deals at priority 10 (above the Prebid ones at 12), direct ones listed above them.</summary>
    public static IReadOnlyList<PlannedDeal> PlanDeals(PrebidSettings prebid, List<string>? problems = null)
    {
        var plan = new List<PlannedDeal>();
        foreach (var deal in prebid.Deals.Where(d => d.Enabled))
        {
            var targets = (deal.SlotTypes.Count == 0 ? "all slots" : string.Join(", ", deal.SlotTypes))
                + (deal.Sections.Count == 0 ? "" : "; sections " + string.Join(", ", deal.Sections));
            if (deal.Kind == DealKinds.Ssp && deal.Bidder is { } bidder)
                plan.Add(new PlannedDeal($"{NamePrefix}deal {bidder} {deal.DealId}", deal.Kind, $"hb_deal_{bidder}", deal.DealId, deal.CpmUsd, DealPriority, targets));
            else if (deal.Kind == DealKinds.Direct)
                plan.Add(new PlannedDeal($"GAM deal {deal.DealId}", deal.Kind, null, deal.DealId, deal.CpmUsd, DirectPriority, targets));
        }
        var ssp = plan.Count(d => d.Kind == DealKinds.Ssp);
        if (ssp > MaxPerOrder) problems?.Add($"{ssp} deal line items need more than one order (GAM takes {MaxPerOrder} per order).");
        if (plan.Any(d => d.Kind == DealKinds.Ssp) && prebid.Buckets.Count > 0 && prebid.Deals.Any(d => d.Kind == DealKinds.Ssp && d.Enabled && d.CpmUsd == 0))
            problems?.Add("An SSP deal with a price of 0 gets a line item that never outbids anything; set the deal's agreed price.");
        return plan.OrderBy(d => d.Priority).ThenBy(d => d.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>Every <c>hb_pb</c> value the buckets make, ascending: each bucket's step up to its max.</summary>
    public static IEnumerable<decimal> PricePoints(PrebidSettings prebid)
    {
        var previous = 0m;
        foreach (var bucket in prebid.Buckets.OrderBy(b => b.Max))
        {
            if (bucket.Increment <= 0) yield break;
            for (var price = previous + bucket.Increment; price <= bucket.Max; price += bucket.Increment) yield return price;
            previous = bucket.Max;
        }
    }
}

/// <summary>
/// What our Prebid Server reads from the Ads Server (its stored-requests HTTP fetcher): a request per account with
/// the price granularity and timeout, and an imp per slot type with the server bidders' parameters. Server bidders
/// only; browser bidders are in the page config.
/// </summary>
public static class PbsStoredRequests
{
    public static string RequestId(PrebidSettings prebid) => prebid.AccountId;

    public static string ImpId(PrebidSettings prebid, string slotCode) => $"{prebid.AccountId}-{slotCode}";

    public static JsonObject Request(PrebidSettings prebid) => new()
    {
        ["tmax"] = prebid.PbsTimeoutMs,
        ["cur"] = new JsonArray("USD"),
        ["ext"] = new JsonObject
        {
            ["prebid"] = new JsonObject
            {
                ["targeting"] = new JsonObject
                {
                    ["pricegranularity"] = new JsonObject
                    {
                        ["precision"] = 2,
                        ["ranges"] = new JsonArray([.. prebid.Buckets.Select(b => (JsonNode)new JsonObject { ["max"] = b.Max, ["increment"] = b.Increment })])
                    },
                    ["includewinners"] = true,
                    ["includebidderkeys"] = true
                }
                // No "cache": display bids go to GAM as key-values and need no Prebid Cache (asking for one without a cache
                // configured makes every auction report an error). Video (G4) adds it.
            }
        }
    };

    public static JsonObject Imp(PrebidSettings prebid, string slotCode, DateOnly? today = null)
    {
        var bidders = new JsonObject();
        foreach (var bidder in prebid.Bidders.Where(b => b.Enabled && b.Mode == BidderModes.Server))
            if (bidder.ParamsFor(slotCode) is { } json && JsonNode.Parse(json) is JsonObject parameters)
                bidders[bidder.Code] = parameters;
        var imp = new JsonObject { ["ext"] = new JsonObject { ["prebid"] = new JsonObject { ["bidder"] = bidders } } };
        if (Pmp(prebid, slotCode, today ?? DateOnly.FromDateTime(DateTime.UtcNow)) is { } pmp) imp["pmp"] = pmp;
        return imp;
    }

    /// <summary>
    /// <c>imp.pmp</c> with the active SSP deals of the bidders that want them (<see cref="Bidder.SendDeals"/>). The stored imp has
    /// no section, so a deal limited to sections is not sent here.
    /// </summary>
    public static JsonObject? Pmp(PrebidSettings prebid, string slotCode, DateOnly today)
    {
        var wanting = prebid.Bidders.Where(b => b.Enabled && b.Mode == BidderModes.Server && b.SendDeals).Select(b => b.Code).ToHashSet(StringComparer.Ordinal);
        var deals = prebid.Deals.Where(d => d.Kind == DealKinds.Ssp && d.Bidder is not null && wanting.Contains(d.Bidder) && d.ActiveOn(today)
                && d.Sections.Count == 0 && (d.SlotTypes.Count == 0 || d.SlotTypes.Contains(slotCode)))
            .Select(d => (JsonNode)new JsonObject { ["id"] = d.DealId, ["bidfloor"] = d.CpmUsd, ["bidfloorcur"] = "USD" }).ToArray();
        return deals.Length == 0 ? null : new JsonObject { ["private_auction"] = 0, ["deals"] = new JsonArray(deals) };
    }

    /// <summary>The answer to <c>?request-ids=[…]&amp;imp-ids=[…]</c>: only the ids asked for that exist.</summary>
    public static JsonObject Answer(AdsSettings settings, IReadOnlyCollection<string> requestIds, IReadOnlyCollection<string> impIds, DateOnly? today = null)
    {
        var prebid = settings.Prebid;
        var requests = new JsonObject();
        if (requestIds.Contains(RequestId(prebid))) requests[RequestId(prebid)] = Request(prebid);
        var imps = new JsonObject();
        foreach (var slot in settings.Slots)
            if (impIds.Contains(ImpId(prebid, slot.Code))) imps[ImpId(prebid, slot.Code)] = Imp(prebid, slot.Code, today);
        return new JsonObject { ["requests"] = requests, ["imps"] = imps };
    }
}
