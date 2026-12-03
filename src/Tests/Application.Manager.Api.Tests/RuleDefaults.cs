using Application.Manager.Api.Accounts;
using Domain.Game.Accounts;
using Domain.Game.Rules;

namespace Application.Manager.Api.Tests;

/// <summary>The default numbers of the manager-side settings groups, and settings for tests that need others.</summary>
internal static class RuleDefaults
{
    public static readonly ProgressionOptions Xp = new();

    public static readonly CoinOptions Coins = new();

    /// <summary>The defaults, but no offer of the day: what a cosmetics service built without settings had before the settings groups.</summary>
    public static AccountSettings NoOffer { get; } = Offer(0);

    /// <summary>The defaults with an offer of the day this much cheaper.</summary>
    public static AccountSettings Offer(int percent) => AccountSettings.Of(new GameplayConfig { Coins = new CoinOptions { OfferPercent = percent } });

    /// <summary>The defaults with these cosmetic drop settings.</summary>
    public static AccountSettings Drops(CosmeticDropOptions drops) => AccountSettings.Of(new GameplayConfig { CosmeticDrops = drops });
}
