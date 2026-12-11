namespace ModularBlazor.Modules.Ads.Server.Designer.Contracts;

/// <summary>
/// A module's contribution to a studio's block toolbox: an entry that inserts a block of <see cref="TemplateId"/> and the
/// component that edits the selected block's data in the Properties pane. Read from the module's metadata, like the shell
/// contribution attributes (no code is run), so the studio can list the entry before the module is downloaded.
/// <para>
/// <b>Provisional home.</b> The studio does not read this yet (plan item O9): it is defined here, as the smallest contract
/// the Designer package needs, so that A2-4 can move it, unchanged, into the package both sides reference (the platform's
/// Abstractions, next to <c>DockPanelAttribute</c>) and this package then only changes its <c>using</c>.
/// </para>
/// The editor component takes <c>[Parameter] JsonElement? Data</c> (the block's data as the design holds it),
/// <c>bool ReadOnly</c>, <c>string? View</c> and <c>EventCallback&lt;JsonElement&gt; DataChanged</c> (the whole new data; the studio
/// writes it as one Undo step).
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class StudioBlockContributionAttribute(string templateId, string title, Type editorComponent) : Attribute
{
    /// <summary>The block template's id in the studio's block catalog ("ad-slot").</summary>
    public string TemplateId { get; } = templateId;

    /// <summary>English title of the toolbox entry; the module's i18n files translate it.</summary>
    public string Title { get; } = title;

    /// <summary>The Properties editor, a component of the module's own assembly.</summary>
    public Type EditorComponent { get; } = editorComponent;

    /// <summary>The studio's key ("contentdesigner").</summary>
    public string Studio { get; set; } = "";

    /// <summary>A Lucide icon name for the toolbox.</summary>
    public string? Icon { get; set; }

    /// <summary>Permissions (all of them: the studio's own right to place the block) for the entry and the editor to be enabled.</summary>
    public string[] Permissions { get; set; } = [];
}
