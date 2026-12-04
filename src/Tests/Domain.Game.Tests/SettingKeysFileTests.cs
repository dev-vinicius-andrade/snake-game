using System.Text.Encodings.Web;
using System.Text.Json;
using Domain.Game.Settings;

namespace Domain.Game.Tests;

/// <summary>
/// The site keeps a copy of every setting's key with its English label and description (Application.Ui/src/locales/settingKeys.json), so its
/// specs can check that both locales name every setting. A setting added, removed or reworded here must be copied there. The file is read by specs
/// only, never by the site's code: the owner-only settings it lists (the bots) must not reach a browser, so their texts come from the manager, to the owner.
/// </summary>
public sealed class SettingKeysFileTests
{
    private const string UpdateVariable = "UPDATE_SETTING_KEYS";

    private sealed record SettingKey(string Key, string Group, string Label, string Description, bool OwnerOnly);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Set UPDATE_SETTING_KEYS=1 to rewrite the file from the schema.</summary>
    [Fact]
    public void SiteCopyOfTheSettingKeys_IsTheSchema()
    {
        var path = SourceFilePath();
        var expected = Render();
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
            File.WriteAllText(path, expected);

        var committed = File.Exists(path) ? Normalized(File.ReadAllText(path)) : "";

        Assert.True(committed == expected,
            $"{path} differs from GameSettings.Schema. Regenerate it with {UpdateVariable}=1 dotnet test --filter {nameof(SettingKeysFileTests)}, "
            + "then give every new key a label (and description) in the site's en.ts and pt.ts under admin.rules.");
    }

    private static string Render()
    {
        var keys = GameSettings.Schema
            .Select(setting => new SettingKey(setting.Key, setting.Key[..setting.Key.IndexOf('.')], setting.Label, setting.Description, setting.OwnerOnly))
            .OrderBy(setting => setting.Key, StringComparer.Ordinal);
        return Normalized(JsonSerializer.Serialize(keys, Json));
    }

    private static string Normalized(string text) => text.Replace("\r\n", "\n").TrimEnd('\n') + "\n";

    /// <summary>Where the file lives in the source tree, found from the test binaries.</summary>
    private static string SourceFilePath()
    {
        var relative = Path.Combine("Application", "Application.Ui", "src", "locales");
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, relative)))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, relative, "settingKeys.json");
    }
}
