using System.Text.Json;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Gameplay;
using Application.Manager.Api.Rooms;
using Domain.Game.Rules;
using Domain.Game.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Application.Manager.Api.Tests;

/// <summary>
/// The owner-only settings (the bots) have their Portuguese texts in the manager, not in the site's locale files that every player downloads: one for
/// each such setting, sent with the schema to the owner and to nobody else.
/// </summary>
public sealed class OwnerSettingTextsTests
{
    private static readonly IReadOnlyList<SettingDescriptor> OwnerOnly = GameSettings.Schema.Where(setting => setting.OwnerOnly).ToList();

    [Fact]
    public void EveryOwnerOnlySetting_HasAPortugueseLabel_AndADescriptionWhenTheEnglishHasOne()
    {
        Assert.NotEmpty(OwnerOnly);
        var missing = OwnerOnly.Where(setting => !OwnerSettingTexts.Portuguese.TryGetValue(setting.Key, out var text)
                                                 || string.IsNullOrWhiteSpace(text.Label)
                                                 || (setting.Description != "" && string.IsNullOrWhiteSpace(text.Description)))
            .Select(setting => setting.Key);
        Assert.Empty(missing);
    }

    [Fact]
    public void ThereIsNoTextForASettingThatIsNotOwnerOnly()
    {
        var ownerOnly = OwnerOnly.Select(setting => setting.Key).ToHashSet(StringComparer.Ordinal);
        Assert.Empty(OwnerSettingTexts.Portuguese.Keys.Where(key => !ownerOnly.Contains(key)));
    }

    [Fact]
    public void TheOwnersSchema_HasThePortugueseTexts_OfTheOwnerOnlySettingsOnly()
    {
        var settings = SchemaFor(isOwner: true).GetProperty("settings").EnumerateArray().ToList();

        var targetSnakes = settings.Single(setting => setting.GetProperty("key").GetString() == "bots.targetSnakes");
        Assert.Equal(OwnerSettingTexts.Portuguese["bots.targetSnakes"].Label, targetSnakes.GetProperty("labelPt").GetString());
        Assert.Equal(OwnerSettingTexts.Portuguese["bots.targetSnakes"].Description, targetSnakes.GetProperty("descriptionPt").GetString());
        var shotRange = settings.Single(setting => setting.GetProperty("key").GetString() == "snakeRules.shotRange");
        Assert.False(shotRange.TryGetProperty("labelPt", out _));
    }

    [Fact]
    public void ANonOwnersSchema_HasNoOwnerOnlySetting_NorAPortugueseTextOfOne()
    {
        var text = SchemaFor(isOwner: false).GetRawText();

        Assert.DoesNotContain("labelPt", text, StringComparison.Ordinal);
        Assert.DoesNotContain("descriptionPt", text, StringComparison.Ordinal);
        Assert.All(OwnerOnly, setting => Assert.DoesNotContain($"\"{setting.Key}\"", text, StringComparison.Ordinal));
        Assert.All(OwnerSettingTexts.Portuguese.Values, portuguese => Assert.DoesNotContain(JsonSerializer.Serialize(portuguese.Label, GameplayConfig.Json), text, StringComparison.Ordinal));
    }

    private static JsonElement SchemaFor(bool isOwner)
    {
        var http = new DefaultHttpContext();
        if (!isOwner) http.Items[AdminAuth.AccountItem] = Guid.NewGuid();
        var controller = new AdminGameSettingsController(new GameSettingsService(new GameplayConfigStore()))
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
        var result = Assert.IsType<OkObjectResult>(controller.Schema());
        return JsonSerializer.SerializeToElement(result.Value, GameplayConfig.Json);
    }
}
