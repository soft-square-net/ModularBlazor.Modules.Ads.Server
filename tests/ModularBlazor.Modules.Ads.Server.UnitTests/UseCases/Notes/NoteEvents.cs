using System.Text.Json;
using soft.square.net.WebApi.Contracts.Live;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.Notes.Events;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.UseCases.Notes;

/// <summary>The module's integration events and live topics: names, patterns and the example handler.</summary>
public class NoteEvents
{
    private readonly ILiveNotifier _live = Substitute.For<ILiveNotifier>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IntegrationEnvelope Envelope(string type, object data) =>
        new(Guid.NewGuid(), type, "acme", "note:7", DateTimeOffset.UtcNow, "corr", "ads",
            JsonSerializer.SerializeToElement(data, IntegrationEnvelope.JsonOptions));

    [Fact]
    public void TheNamesAreValidAndTheManifestPatternsMatchTheEvents()
    {
        IntegrationTypes.IsValidType(AdsEvents.NoteEdited).ShouldBeTrue();
        AdsEvents.Subscriptions.ShouldAllBe(p => IntegrationTypes.IsValidPattern(p));
        AdsEvents.Subscriptions.ShouldContain(p => IntegrationTypes.Matches(p, AdsEvents.NoteEdited));
        AdsEvents.NoteTopic(7).ShouldBe("ads:note:7");
        AdsEvents.LiveTopicKinds.ShouldContain(new LiveTopic("note", AdsPermissions.Read));
    }

    [Fact]
    public async Task AnEditedNoteIsPushedToItsLiveTopic()
    {
        await new NoteEditedLiveHandler(_live).HandleAsync(Envelope(AdsEvents.NoteEdited, new NoteEdited(7, 3, "Title")), Ct);

        await _live.Received(1).PublishAsync("ads:note:7", NoteEditedLiveHandler.MessageType,
            Arg.Is<JsonElement?>(p => p!.Value.GetProperty("version").GetInt32() == 3), 3, Ct);
    }

    [Fact]
    public async Task OtherNoteEventsAreIgnored()
    {
        await new NoteEditedLiveHandler(_live).HandleAsync(Envelope("ads.note-archived.v1", new { id = 7 }), Ct);

        await _live.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default, default, default);
    }
}
