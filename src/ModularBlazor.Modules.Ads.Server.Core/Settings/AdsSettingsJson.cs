using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ModularBlazor.Modules.Ads.Server.Core.Settings;

/// <summary>How a settings version is stored: web JSON (camelCase) without nulls; unknown properties are ignored on read.</summary>
public static class AdsSettingsJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // stored, never written into a page
    };

    public static string Write(AdsSettings settings) => JsonSerializer.Serialize(settings, Options);

    public static AdsSettings Read(string json) => JsonSerializer.Deserialize<AdsSettings>(json, Options) ?? new AdsSettings();
}
