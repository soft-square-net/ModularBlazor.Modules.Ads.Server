using System.Text.Json;
using Ardalis.Specification;
using soft.square.net.WebApi.Contracts.Packs;
using ModularBlazor.Modules.Ads.Server.Core;
using ModularBlazor.Modules.Ads.Server.Core.NoteAggregate;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.Packs;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.UseCases.Packs;

/// <summary>The notes part of a configuration pack: export, plan, install (all or nothing, again a no-op) and rights.</summary>
public class NotePackContributorTests
{
    private readonly IRepository<Note> _notes = Substitute.For<IRepository<Note>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly TestClock _clock = new();
    private readonly List<Note> _stored = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Runs the work at once, as the database's transaction would.</summary>
    private sealed class NoTransaction : IPackTransaction
    {
        public int Runs { get; private set; }

        public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct)
        {
            Runs++;
            return work(ct);
        }
    }

    private readonly NoTransaction _transaction = new();

    public NotePackContributorTests()
    {
        _access.UserId.Returns("user-1");
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _notes.ListAsync(Arg.Any<ISpecification<Note>>(), Arg.Any<CancellationToken>())
            .Returns(call => _stored.Where(n => call.Arg<ISpecification<Note>>().IsSatisfiedBy(n)).ToList());
        _notes.AddAsync(Arg.Any<Note>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _stored.Add(call.Arg<Note>());
            return call.Arg<Note>();
        });
    }

    private NotePackContributor Contributor() => new(_notes, _access, _clock, _transaction);

    private Note Stored(string title, string body)
    {
        var note = Note.Create("someone", title, body, _clock.Now);
        _stored.Add(note);
        return note;
    }

    private static PackPartRequest Request(object content, params string[] replace) =>
        new(JsonSerializer.SerializeToElement(content, NotePackContent.Json), [], [], replace);

    private static object Part(params (string Title, string? Body)[] notes) => new
    {
        format = NotePackContent.FormatName,
        version = NotePackContent.CurrentVersion,
        notes = notes.Select(n => new { title = n.Title, body = n.Body })
    };

    [Fact]
    public async Task ExportCarriesTheChosenNotesByTitleAndWarnsOfMissingOnes()
    {
        Stored("Welcome", "Hello");
        Stored("Other", "");

        var exported = await Contributor().ExportAsync(new([new(NotePackContent.NoteType, "Welcome"), new(NotePackContent.NoteType, "Gone")]), Ct);

        var content = exported.Content!.Value.Deserialize<NotePackContent>(NotePackContent.Json)!;
        content.Format.ShouldBe(NotePackContent.FormatName);
        content.Notes.ShouldBe([new PackedNote("Welcome", "Hello")]);
        exported.Requires.ShouldBeEmpty();
        exported.Warnings.ShouldBe(["There is no note 'Gone' here."]);
    }

    [Fact]
    public async Task PlanCreatesWhatIsMissingSkipsTheSameAndKeepsADifferentOne()
    {
        Stored("Same", "body");
        Stored("Changed", "ours");

        var plan = await Contributor().PlanAsync(Request(Part(("New", "x"), ("Same", "body"), ("Changed", "theirs"))), Ct);

        plan.Items.Select(i => (i.Key, i.Action, i.Replaceable)).ShouldBe(
            [("New", PackActions.Create, false), ("Same", PackActions.Skip, false), ("Changed", PackActions.Conflict, true)]);
        plan.Provides.Select(p => p.Key).ShouldBe(["New", "Same", "Changed"]);
        await _notes.DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task ApplyCreatesInOneTransactionAndAgainChangesNothing()
    {
        var applied = await Contributor().ApplyAsync(Request(Part(("Welcome", "Hello"))), Ct);

        applied.Items.ShouldHaveSingleItem().Action.ShouldBe(PackActions.Create);
        applied.Undo.ShouldNotBeNull();
        _stored.ShouldHaveSingleItem().CreatedBy.ShouldBe("user-1");
        _transaction.Runs.ShouldBe(1);

        var again = await Contributor().ApplyAsync(Request(Part(("Welcome", "Hello"))), Ct);
        again.Items.ShouldHaveSingleItem().Action.ShouldBe(PackActions.Skip);
        again.Undo.ShouldBeNull();
        _transaction.Runs.ShouldBe(1);
    }

    [Fact]
    public async Task ApplyReplacesOnlyWhenAsked()
    {
        var ours = Stored("Changed", "ours");

        var applied = await Contributor().ApplyAsync(Request(Part(("Changed", "theirs")), $"{NotePackContent.NoteType}:Changed"), Ct);

        applied.Items.ShouldHaveSingleItem().Action.ShouldBe(PackActions.Update);
        ours.Body.ShouldBe("theirs");
        await _notes.Received(1).UpdateAsync(ours, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WithoutTheWriteRightNothingIsSaved()
    {
        _access.HasPermissionAsync(AdsPermissions.Write, Arg.Any<CancellationToken>()).Returns(false);

        var applied = await Contributor().ApplyAsync(Request(Part(("Welcome", "Hello"))), Ct);

        applied.Items.ShouldHaveSingleItem().Blocks.ShouldBeTrue();
        _stored.ShouldBeEmpty();
        _transaction.Runs.ShouldBe(0);
    }

    [Fact]
    public async Task ASystemInstallNeedsNoUser()
    {
        _access.UserId.Returns((string?)null);
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        var applied = await Contributor().ApplyAsync(Request(Part(("Welcome", "Hello"))) with { System = true }, Ct);

        applied.Items.ShouldHaveSingleItem().Action.ShouldBe(PackActions.Create);
        _stored.ShouldHaveSingleItem().CreatedBy.ShouldBe(NotePackContributor.SystemAuthor);
    }

    [Theory]
    [InlineData("""{ "format": "other", "version": 1, "notes": [ { "title": "A" } ] }""")]
    [InlineData("""{ "format": "ads.notes", "version": 9, "notes": [ { "title": "A" } ] }""")]
    [InlineData("""{ "format": "ads.notes", "version": 1, "notes": [] }""")]
    [InlineData("""{ "format": "ads.notes", "version": 1, "notes": [ { "title": "A" }, { "title": "A" } ] }""")]
    public async Task APartItCannotReadBlocks(string json)
    {
        var plan = await Contributor().PlanAsync(new(JsonDocument.Parse(json).RootElement.Clone(), [], [], []), Ct);

        plan.Items.ShouldHaveSingleItem().Blocks.ShouldBeTrue();
    }
}
