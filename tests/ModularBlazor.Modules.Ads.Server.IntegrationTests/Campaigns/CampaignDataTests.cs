using Microsoft.EntityFrameworkCore;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.IntegrationTests.Data;
using Shouldly;
using soft.square.net.WebApi.Data;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.IntegrationTests.Campaigns;

public class CampaignDataTests : IDisposable
{
    private readonly AdsDatabase _db = new();
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Of_two_sponsorships_saved_at_the_same_time_only_one_is_kept()
    {
        var settings = AdsSettings.Starter();
        int advertiser;
        await using (var setup = _db.For("acme"))
        {
            var added = Advertiser.Create(new AdvertiserData { Name = "Tamr Co" }, "u1", Now);
            await new EfRepository<Advertiser>(setup).AddAsync(added, Ct);
            await new EfRepository<BookingLedger>(setup).AddAsync(new BookingLedger(), Ct);
            advertiser = added.Id;
        }
        var data = new CampaignData
        {
            AdvertiserId = advertiser, Name = "Week", Pricing = "sponsorship", From = "2027-03-01", To = "2027-03-07",
            FlatPrice = 100, FlatCurrency = "USD"
        };

        // Both requests read the ledger (and would find no booking) before either saves.
        await using var first = _db.For("acme");
        await using var second = _db.For("acme");
        var a = (await new EfRepository<BookingLedger>(first).FirstOrDefaultAsync(new BookingLedgerSpec(), Ct))!;
        var b = (await new EfRepository<BookingLedger>(second).FirstOrDefaultAsync(new BookingLedgerSpec(), Ct))!;
        a.Touch();
        b.Touch();
        await new EfRepository<Campaign>(first).AddAsync(Campaign.Create(data, settings, "u1", Now), Ct);
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() =>
            new EfRepository<Campaign>(second).AddAsync(Campaign.Create(data, settings, "u2", Now), Ct));

        await using var read = _db.For("acme");
        (await read.Campaigns.CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task Campaigns_and_creatives_belong_to_their_tenant()
    {
        await using (var acme = _db.For("acme"))
        {
            var advertiser = Advertiser.Create(new AdvertiserData { Name = "Tamr Co" }, "u1", Now);
            await new EfRepository<Advertiser>(acme).AddAsync(advertiser, Ct);
            var campaign = Campaign.Create(new CampaignData
            {
                AdvertiserId = advertiser.Id, Name = "Dates", From = "2027-02-01", To = "2027-02-28",
                Prices = [new TierPrice { Tier = "eg", Amount = 25, Currency = "EGP" }]
            }, AdsSettings.Starter(), "u1", Now);
            await new EfRepository<Campaign>(acme).AddAsync(campaign, Ct);
        }
        await using var globex = _db.For("globex");
        (await globex.Advertisers.CountAsync(Ct)).ShouldBe(0);
        (await globex.Campaigns.CountAsync(Ct)).ShouldBe(0);
        await using var again = _db.For("acme");
        (await again.Campaigns.SingleAsync(Ct)).Data().Prices.Single().Currency.ShouldBe("EGP");
    }
}
