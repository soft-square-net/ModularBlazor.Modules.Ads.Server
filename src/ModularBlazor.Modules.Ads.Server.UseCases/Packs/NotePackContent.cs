using System.Text.Json;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Packs;

/// <summary>
/// This module's part of a configuration pack (<see cref="soft.square.net.WebApi.Contracts.Packs.PackPart.Content"/>):
/// notes, named by title. Its shape is the module's own and versioned (<see cref="Format"/>, <see cref="Version"/>); no
/// database id travels in it.
/// <code>
/// { "format": "ads.notes", "version": 1, "notes": [ { "title": "Welcome", "body": "..." } ] }
/// </code>
/// </summary>
public sealed record NotePackContent(string Format, int Version, IReadOnlyList<PackedNote> Notes)
{
    public const string FormatName = "ads.notes";
    public const int CurrentVersion = 1;

    /// <summary>The resource type of a note in plans, catalogs and <c>requires</c> lists (it starts with the module id).</summary>
    public const string NoteType = "ads.note";

    public const int MaxNotes = 200;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}

/// <summary>One note of a pack.</summary>
public sealed record PackedNote(string Title, string? Body);
