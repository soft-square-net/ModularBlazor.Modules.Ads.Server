using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ModularBlazor.Modules.Ads.Server.Admin.Tests;

/// <summary>
/// Golden files: a rendered component's markup, kept in Golden/{name}.html next to this file, so a change in what a page
/// shows (a text, a translation, an attribute) shows in the PR's diff of those files. <c>UPDATE_GOLDEN=1</c> rewrites
/// them; a missing file is written and fails the test, to be reviewed and committed.
/// </summary>
public static partial class Golden
{
    public static void Match(string name, string markup, [CallerFilePath] string here = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(here)!, "Golden", name + ".html");
        var actual = Normalize(markup);
        if (Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(path, actual);
            return;
        }
        if (!File.Exists(path))
        {
            File.WriteAllText(path, actual);
            Assert.Fail($"Golden file {name}.html was missing and has been written; review it and run again.");
        }
        File.ReadAllText(path).ReplaceLineEndings("\n").ShouldBe(actual, $"Golden file {name}.html differs (UPDATE_GOLDEN=1 rewrites it).");
    }

    /// <summary>
    /// The markup without what changes from run to run: bUnit's event handler ids and element references
    /// (<c>blazor:onclick="3"</c>, <c>blazor:elementReference="..."</c>), trailing spaces and blank lines.
    /// </summary>
    public static string Normalize(string markup)
    {
        var text = BlazorAttribute().Replace(markup, "").ReplaceLineEndings("\n");
        var lines = text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0);
        return string.Join("\n", lines) + "\n";
    }

    [GeneratedRegex("""\s+blazor:[\w:]+(="[^"]*")?""")]
    private static partial Regex BlazorAttribute();
}
