using System.Globalization;

namespace ModularBlazor.Modules.Ads.Server.Designer.Blocks;

/// <summary>Numbers and sizes as the Studio shows them: Arabic-Indic digits in the Arabic UI («٣٢٠×٥٠»), Western digits otherwise.</summary>
public static class AdText
{
    public static bool IsArabic => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";

    /// <summary>Replaces the digits of <paramref name="text"/> by Arabic-Indic digits when the UI is Arabic.</summary>
    public static string Digits(string text)
    {
        if (!IsArabic) return text;
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            if (chars[i] is >= '0' and <= '9') chars[i] = (char)('٠' + (chars[i] - '0'));
        return new string(chars);
    }

    public static string Number(int value) => Digits(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>"320×50" (digits as <see cref="Digits"/>); an empty string when there is no size.</summary>
    public static string Size((int Width, int Height)? size) => size is { } s ? Digits($"{s.Width}×{s.Height}") : "";
}
