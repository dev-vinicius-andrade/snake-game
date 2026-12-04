using System.Text.Json;

namespace Application.Manager.Api.Gameplay;

/// <summary>A setting's label and description in one language.</summary>
public sealed record SettingText(string Label, string Description);

/// <summary>
/// The Brazilian Portuguese label and description of every owner-only setting (the bots: docs/BOTS.md), sent with the schema to the owner alone. The site's
/// locale files are in the bundle every player downloads, and bots pass for people everywhere a browser looks, so these texts live here, in
/// <c>Gameplay/OwnerSettingTexts.Portuguese.json</c> embedded in this project. A test (OwnerSettingTextsTests) fails when an owner-only setting has none.
/// </summary>
public static class OwnerSettingTexts
{
    private const string Resource = "Application.Manager.Api.Gameplay.OwnerSettingTexts.Portuguese.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The Portuguese texts by setting key.</summary>
    public static IReadOnlyDictionary<string, SettingText> Portuguese { get; } = Load();

    private static IReadOnlyDictionary<string, SettingText> Load()
    {
        using var stream = typeof(OwnerSettingTexts).Assembly.GetManifestResourceStream(Resource)
                           ?? throw new InvalidOperationException($"The embedded texts of the owner-only settings ({Resource}) are missing.");
        var texts = JsonSerializer.Deserialize<Dictionary<string, SettingText>>(stream, Json) ?? [];
        return new Dictionary<string, SettingText>(texts, StringComparer.Ordinal);
    }
}
