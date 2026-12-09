using System.Globalization;
using System.Text;
using System.Text.Json;
using soft.square.net.WebApi.Contracts.Packs;
using soft.square.net.WebApi.Contracts.Providers;
using ModularBlazor.Modules.Ads.Server.Core;
using ModularBlazor.Modules.Ads.Server.Core.NoteAggregate;
using ModularBlazor.Modules.Ads.Server.Core.NoteAggregate.Specifications;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Packs;

/// <summary>
/// The module's side of configuration packs (<see cref="IConfigurationPackContributor"/>), as DynamicFields' fields and
/// ContentDesigner's templates have it: a pack carries notes by title.
/// <list type="bullet">
/// <item>A note the tenant does not have is created; one with the same title and body is skipped; one with the same
/// title and another body is kept, unless the caller replaces it (<see cref="PackPartRequest.Replace"/>).</item>
/// <item>A missing right or a note the aggregate refuses blocks: nothing of the part is saved.</item>
/// <item>Installing the same pack again changes nothing: every item is a skip.</item>
/// </list>
/// The manifest declares it (<c>Providers</c>, <see cref="ProviderContracts.ConfigurationPack"/> with the module id as
/// the key) and <c>ServiceConfigs</c> registers it. Replace notes with the module's own configuration, or delete the
/// folder, the provider and the registration when the module has nothing a tenant would copy.
/// </summary>
public sealed class NotePackContributor(
    IRepository<Note> notes,
    IAccessScopes access,
    TimeProvider clock,
    IPackTransaction transaction) : IConfigurationPackContributor
{
    public const string ModuleKey = "ads";

    /// <summary>Who made what the platform itself installed (a tenant seed): there is no user.</summary>
    public const string SystemAuthor = "platform:pack";

    public string Key => ModuleKey;

    // ---- catalog and export ----

    public async Task<PackCatalog> ListAsync(CancellationToken ct)
    {
        if (!await access.HasPermissionAsync(AdsPermissions.Read, ct)) return new([]);
        var titles = await notes.ListAsync(new NoteTitlesSpec(), ct);
        return new([.. titles.Distinct(StringComparer.Ordinal).Select(t => new PackCatalogItem(NotePackContent.NoteType, t, t))]);
    }

    public async Task<PackExported> ExportAsync(PackExportRequest request, CancellationToken ct)
    {
        if (!await access.HasPermissionAsync(AdsPermissions.Read, ct))
            return new(null, [], ["You may not read this tenant's notes."]);

        var wanted = request.Selection.Where(s => s.Type == NotePackContent.NoteType).Select(s => s.Key)
            .Distinct(StringComparer.Ordinal).ToList();
        var found = (await notes.ListAsync(new NotesByTitleSpec(wanted), ct))
            .GroupBy(n => n.Title, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var warnings = wanted.Where(t => !found.ContainsKey(t)).Select(t => $"There is no note '{t}' here.").ToList();
        if (found.Count == 0) return new(null, [], warnings);
        if (found.Count > NotePackContent.MaxNotes) return new(null, [], [.. warnings, $"A pack holds at most {NotePackContent.MaxNotes} notes."]);

        var content = new NotePackContent(NotePackContent.FormatName, NotePackContent.CurrentVersion,
            [.. wanted.Where(found.ContainsKey).Select(t => new PackedNote(t, found[t].Body is { Length: > 0 } body ? body : null))]);
        // Notes need nothing of other modules; a part that does names it here (type and key), and the host adds it.
        return new(JsonSerializer.SerializeToElement(content, NotePackContent.Json), [], warnings);
    }

    // ---- plan, apply, undo ----

    public async Task<PackPlan> PlanAsync(PackPartRequest request, CancellationToken ct)
    {
        var run = await RunAsync(request, write: false, ct);
        return new(run.Items, run.Provides, run.State.ToString());
    }

    public async Task<PackApplied> ApplyAsync(PackPartRequest request, CancellationToken ct)
    {
        var planned = await RunAsync(request, write: false, ct);
        if (planned.Blocks || !planned.Changes) return new(planned.Items, planned.Provides);
        if (!request.System && access.UserId is not { Length: > 0 })
            return new([Refused("Sign in first.")], []);

        Run done;
        try
        {
            done = await transaction.RunAsync(async token =>
            {
                var run = await RunAsync(request, write: true, token);
                // Something changed since the plan: give up the whole transaction.
                return run.Blocks ? throw new Blocked(run) : run;
            }, ct);
        }
        catch (Blocked blocked)
        {
            return new(blocked.Run.Items, blocked.Run.Provides);
        }
        return new(done.Items, done.Provides, JsonSerializer.SerializeToElement(done.Undo, NotePackContent.Json));
    }

    public async Task UndoAsync(PackUndoRequest request, CancellationToken ct)
    {
        var undo = request.Undo.Deserialize<PackUndo>(NotePackContent.Json) ?? throw new ArgumentException("Not an undo token.", nameof(request));
        if (!request.System && !await access.HasPermissionAsync(AdsPermissions.Write, ct))
            throw new UnauthorizedAccessException("You may not undo this.");

        await transaction.RunAsync(async token =>
        {
            // Each only while it is as the pack left it: what somebody changed since stays.
            foreach (var made in undo.Created)
                if (await notes.FirstOrDefaultAsync(new NoteByIdSpec(made.Id), token) is { } note && note.Version == made.Version)
                    await notes.DeleteAsync(note, token);
            foreach (var was in undo.Replaced)
                if (await notes.FirstOrDefaultAsync(new NoteByIdSpec(was.Id), token) is { } note && note.Version == was.Version)
                {
                    note.Edit(note.Title, was.Body, clock.GetUtcNow());
                    await notes.UpdateAsync(note, token);
                }
            return true;
        }, ct);
    }

    /// <summary>The plan, and with <paramref name="write"/> the same steps saved.</summary>
    private async Task<Run> RunAsync(PackPartRequest request, bool write, CancellationToken ct)
    {
        var run = new Run();
        if (Read(request.Content, out var pack) is { } problem)
        {
            run.Items.Add(Refused(problem));
            return run;
        }

        var may = request.System || await access.HasPermissionAsync(AdsPermissions.Write, ct);
        var author = !request.System && access.UserId is { Length: > 0 } me ? me : SystemAuthor;
        var replace = request.Replace.ToHashSet(StringComparer.Ordinal);
        var here = (await notes.ListAsync(new NotesByTitleSpec([.. pack.Notes.Select(n => n.Title)]), ct))
            .GroupBy(n => n.Title, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var now = clock.GetUtcNow();

        foreach (var source in pack.Notes)
        {
            PackItem Item(string action, string? detail = null, bool replaceable = false, bool blocks = false) =>
                new(NotePackContent.NoteType, source.Title, action, detail, replaceable, blocks);

            here.TryGetValue(source.Title, out var match);
            if (match is not null) run.State.Append(CultureInfo.InvariantCulture, $"note:{match.Id}={match.Version};");
            if (match is not null && match.Body == (source.Body ?? ""))
            {
                run.Add(Item(PackActions.Skip));
                continue;
            }
            if (match is not null && !replace.Contains($"{NotePackContent.NoteType}:{source.Title}"))
            {
                run.Add(Item(PackActions.Conflict, "A different note has this title; this tenant's is kept.", replaceable: true));
                continue;
            }
            if (!may)
            {
                run.Add(Item(PackActions.Conflict, "You may not create or change notes.", blocks: true));
                continue;
            }

            Note made;
            try { made = Note.Create(author, source.Title, source.Body, now); } // the aggregate's own rules
            catch (DomainException e)
            {
                run.Add(Item(PackActions.Conflict, e.Message, blocks: true));
                continue;
            }

            if (match is null)
            {
                run.Add(Item(PackActions.Create), changes: true);
                if (!write) continue;
                made = await notes.AddAsync(made, ct);
                run.Undo.Created.Add(new(made.Id, made.Version));
            }
            else
            {
                run.Add(Item(PackActions.Update), changes: true);
                if (!write) continue;
                var body = match.Body;
                match.Edit(match.Title, source.Body, now);
                await notes.UpdateAsync(match, ct);
                run.Undo.Replaced.Add(new(match.Id, match.Version, body));
            }
        }
        return run;
    }

    /// <summary>Why <paramref name="content"/> is not a part this version reads; null when it is one.</summary>
    private static string? Read(JsonElement content, out NotePackContent pack)
    {
        pack = default!;
        try { pack = content.Deserialize<NotePackContent>(NotePackContent.Json)!; }
        catch (JsonException) { return "The notes part of this pack cannot be read."; }
        if (pack is null || pack.Format != NotePackContent.FormatName) return $"The notes part is not '{NotePackContent.FormatName}'.";
        if (pack.Version is < 1 or > NotePackContent.CurrentVersion)
            return $"Version {pack.Version} of the notes part is not supported (up to {NotePackContent.CurrentVersion}).";
        if (pack.Notes is not { Count: > 0 and <= NotePackContent.MaxNotes }) return $"The notes part has 1 to {NotePackContent.MaxNotes} notes.";
        if (pack.Notes.Any(n => n is null || string.IsNullOrWhiteSpace(n.Title))) return "Every note of the pack has a title.";
        if (pack.Notes.GroupBy(n => n.Title, StringComparer.Ordinal).Any(g => g.Count() > 1)) return "The pack has two notes with one title.";
        return null;
    }

    private static PackItem Refused(string detail) => new(NotePackContent.NoteType, "", PackActions.Conflict, detail, Blocks: true);

    private sealed class Run
    {
        public List<PackItem> Items { get; } = [];
        public List<PackResource> Provides { get; } = [];
        public StringBuilder State { get; } = new();
        public PackUndo Undo { get; } = new();
        public bool Changes { get; private set; }
        public bool Blocks => Items.Any(i => i.Blocks);

        public void Add(PackItem item, bool changes = false)
        {
            Items.Add(item);
            Changes |= changes;
            // What will be there afterwards: a kept or skipped note too, so other parts can require it.
            if (!item.Blocks) Provides.Add(new(item.Type, item.Key));
        }
    }

    private sealed class Blocked(Run run) : Exception
    {
        public Run Run { get; } = run;
    }

    /// <summary>What <see cref="UndoAsync"/> takes back: the notes made and the bodies replaced (with the version the pack left).</summary>
    private sealed record PackUndo
    {
        public List<MadeNote> Created { get; init; } = [];
        public List<ReplacedNote> Replaced { get; init; } = [];
    }

    private sealed record MadeNote(int Id, int Version);

    private sealed record ReplacedNote(int Id, int Version, string Body);
}
