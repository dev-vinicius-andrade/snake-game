using System.Text.Json;
using Application.Manager.Api.Accounts;
using Application.Manager.Api.Controllers;
using Application.Manager.Api.Persistence;
using Application.Manager.Api.Tests.Mcp;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Keeping;
using Domain.Game.Rules;
using Library.Commons.Game.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests;

/// <summary>The cap rule of the coins and experience of rule mechanics (docs/RULE_MECHANICS.md): per life, then per account and UTC day.</summary>
public sealed class RulePayoutsTests
{
    private static readonly DateOnly Today = new(2026, 12, 3);

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(40, 40)]
    [InlineData(200, 200)]
    [InlineData(201, 200)]
    [InlineData(long.MaxValue, 200)]
    [InlineData(long.MinValue, 0)]
    public void WhatALifeAsksFor_IsKeptWithinZeroAndTheCapOfALife(long asked, long paid)
        => Assert.Equal(paid, RulePayouts.Pay(asked, 200, 1000, null, 0, Today).Paid);

    [Fact]
    public void ThePayout_StopsAtTheCapOfTheDay_PayingWhatIsLeft()
    {
        var payout = RulePayouts.Pay(200, 200, 1000, Today, 950, Today);

        Assert.Equal(new RulePayout(50, Today, 1000), payout);
        Assert.Equal(new RulePayout(0, Today, 1000), RulePayouts.Pay(200, 200, 1000, Today, 1000, Today));
    }

    [Fact]
    public void WhatWasPaidAnotherDay_DoesNotCount()
        => Assert.Equal(new RulePayout(200, Today, 200), RulePayouts.Pay(200, 200, 1000, Today.AddDays(-1), 1000, Today));

    [Fact]
    public void ADayAlreadyPastItsCap_OrNegative_IsReadAsItsCap_OrNothing()
    {
        Assert.Equal(0, RulePayouts.Pay(200, 200, 1000, Today, 5000, Today).Paid);
        Assert.Equal(new RulePayout(200, Today, 200), RulePayouts.Pay(200, 200, 1000, Today, -300, Today));
    }
}

/// <summary>
/// The manager pays what rule mechanics gave in a life, once per report, with the life's other coins and experience, by one rule for every account
/// (docs/RULE_MECHANICS.md, docs/research/CONFIG_ENGINE.md 3c, decision 7).
/// </summary>
public sealed class RuleRewardsTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    // 23:00 UTC, so an hour later is another UTC day.
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 23, 0, 0, TimeSpan.Zero));
    private readonly FileAccountStore _accounts = new(null);
    private readonly FileStatsStore _stats = new(null);
    private readonly MemoryWalletStore _wallets = new();
    private readonly MemoryProgressStore _progress = new();
    private readonly CosmeticsService _cosmetics;
    private readonly ProgressionService _progression;
    private readonly AchievementService _achievements;
    private int _nextTag = 4711;

    public RuleRewardsTests()
    {
        _cosmetics = new CosmeticsService(_wallets, new CodeCosmeticCatalog(), _time, () => 0.99, settings: RuleDefaults.NoOffer);
        _progression = new ProgressionService(_progress, _time);
        _achievements = new AchievementService(_accounts, _stats, _time, [], cosmetics: _cosmetics, progression: _progression);
    }

    private Account Player(bool isBot = false)
    {
        var account = new Account(Guid.NewGuid(), isBot ? "luca_07" : "Vini", _nextTag++, Account.NoPhrase, _time.GetUtcNow(), [], IsBot: isBot);
        Assert.True(_accounts.TryAdd(account));
        return account;
    }

    /// <summary>A life that did nothing else: no coins of its own, so only the daily experience comes on top of the rules' part.</summary>
    private static Dictionary<string, long> Life() => new() { [StatKeys.Games] = 1 };

    private UnlockedAchievements Report(Account account, long ruleCoins, long ruleXp, Guid? reportId = null)
        => _achievements.Report(account.Id, reportId ?? Guid.NewGuid(), Life(), null, ruleCoins, ruleXp).Value!;

    [Fact]
    public void AReport_PaysTheRulesCoinsAndExperience_AsAPartOfWhatItEarned()
    {
        var account = Player();

        var answer = Report(account, 40, 90);

        Assert.Equal((40L, 40L, 40L), (answer.Coins!.Rules, answer.Coins.Earned, answer.Coins.Balance));
        Assert.Equal(90, answer.Xp!.Rules);
        Assert.Equal(90 + RuleDefaults.Xp.Daily, answer.Xp.Earned);
        Assert.Equal(90 + RuleDefaults.Xp.Daily, _progression.StandingOf(account.Id).Xp);
    }

    [Fact]
    public void AReportSentAgain_PaysNothingTwice()
    {
        var account = Player();
        var id = Guid.NewGuid();
        Report(account, 40, 90, id);

        var again = Report(account, 40, 90, id);

        Assert.Null(again.Coins);
        Assert.Null(again.Xp);
        Assert.Equal(40, _cosmetics.WalletOf(account.Id).Coins);
        Assert.Equal(90 + RuleDefaults.Xp.Daily, _progression.StandingOf(account.Id).Xp);
    }

    [Fact]
    public void ALife_IsPaidAtMostTheCapOfALife_WhateverTheGameServerSends()
    {
        var account = Player();

        var answer = Report(account, 5000, long.MaxValue);

        Assert.Equal(RuleMechanicLimits.MaxCoinsPerLife, answer.Coins!.Rules);
        Assert.Equal(RuleMechanicLimits.MaxXpPerLife, answer.Xp!.Rules);
    }

    [Fact]
    public void NegativeAmounts_PayNothing()
    {
        var account = Player();

        var answer = Report(account, -50, long.MinValue);

        Assert.Equal(0, answer.Coins!.Rules);
        Assert.Equal(0, answer.Xp!.Rules);
        Assert.Equal(0, _cosmetics.WalletOf(account.Id).Coins);
    }

    [Fact]
    public void AnAccount_IsPaidAtMostTheCapOfADay_AcrossReports_ThePartLeftThenNothing()
    {
        var account = Player();
        for (var life = 0; life < 4; life++) Report(account, 190, 400);

        var fifth = Report(account, 200, 400);
        var sixth = Report(account, 200, 400);
        var seventh = Report(account, 200, 400);

        Assert.Equal((200L, 400L), (fifth.Coins!.Rules, fifth.Xp!.Rules));
        Assert.Equal((40L, 0L), (sixth.Coins!.Rules, sixth.Xp!.Rules));
        Assert.Equal((0L, 0L), (seventh.Coins!.Rules, seventh.Xp!.Rules));
        Assert.Equal(RuleMechanicLimits.MaxCoinsPerAccountDay, _cosmetics.WalletOf(account.Id).Coins);
        Assert.Equal(RuleMechanicLimits.MaxXpPerAccountDay + RuleDefaults.Xp.Daily, _progression.StandingOf(account.Id).Xp);
    }

    [Fact]
    public void TheNextUtcDay_PaysAgain()
    {
        var account = Player();
        for (var life = 0; life < 5; life++) Report(account, 200, 400);
        Assert.Equal(0, Report(account, 200, 400).Coins!.Rules);

        _time.Advance(TimeSpan.FromHours(1));
        var tomorrow = Report(account, 200, 400);

        Assert.Equal((200L, 400L), (tomorrow.Coins!.Rules, tomorrow.Xp!.Rules));
    }

    [Fact]
    public void TheCapOfADay_IsPerAccount()
    {
        var first = Player();
        var second = Player();
        for (var life = 0; life < 5; life++) Report(first, 200, 400);

        var ofSecond = Report(second, 200, 400);

        Assert.Equal((200L, 400L), (ofSecond.Coins!.Rules, ofSecond.Xp!.Rules));
    }

    [Fact]
    public void AReportWithoutTheRulesFields_EarnsWhatItEarnedBefore()
    {
        var account = Player();
        var counters = new Dictionary<string, long> { [StatKeys.Games] = 1, [StatKeys.Kills] = 2 };

        var answer = _achievements.Report(account.Id, Guid.NewGuid(), counters, null).Value!;

        Assert.Equal(0, answer.Coins!.Rules);
        Assert.Equal(CoinRules.ForLife(counters, null) + RuleDefaults.Coins.Daily, answer.Coins.Earned);
        Assert.Equal(0, answer.Xp!.Rules);
        Assert.Equal(XpRules.ForLife(counters) + RuleDefaults.Xp.Daily, answer.Xp.Earned);
    }

    [Fact]
    public void TheRulesCoins_DoNotUseUpTheDailyCoins()
    {
        var account = Player();
        Report(account, 40, 0);

        var played = _achievements.Report(account.Id, Guid.NewGuid(), new Dictionary<string, long> { [StatKeys.Games] = 1, [StatKeys.Kills] = 2 }, null).Value!;

        Assert.Equal(RuleDefaults.Coins.Daily, played.Coins!.Daily);
    }

    /// <summary>A guest has no account, so a report for it is refused and nothing is paid to anybody.</summary>
    [Fact]
    public void AGuest_GetsNothing()
    {
        var result = _achievements.Report(Guid.NewGuid(), Guid.NewGuid(), Life(), null, 200, 400);

        Assert.False(result.Succeeded);
        Assert.Equal(StatsErrors.UnknownAccount, result.Error);
        Assert.Equal(new RulePaidCount(0, 0, 0), _cosmetics.RuleCoinsPaidToday());
        Assert.Equal(new RulePaidCount(0, 0, 0), _progression.RuleXpPaidToday());
    }

    /// <summary>A bot's account passes for a person's (docs/BOTS.md): it is paid by exactly the same rule, caps included.</summary>
    [Fact]
    public void ABotsAccount_IsPaidExactlyLikeAPersons()
    {
        var person = Player();
        var bot = Player(isBot: true);

        var ofPerson = Report(person, 5000, 5000);
        var ofBot = Report(bot, 5000, 5000);

        Assert.Equal((ofPerson.Coins!.Rules, ofPerson.Xp!.Rules), (ofBot.Coins!.Rules, ofBot.Xp!.Rules));
        Assert.Equal(ofPerson.Coins.Earned, ofBot.Coins.Earned);
    }

    [Fact]
    public void TheAnswerToAGameServer_HasThePartOfTheRules_InCoinsAndExperience()
    {
        var account = Player();
        var controller = new AccountStatsController(_achievements, new AccountService(_accounts, AccountThrottles.Create(_time), null, new RecoveryPhrase(), new SecretHasher(1), _time))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        var request = JsonSerializer.Deserialize<StatsReportRequest>(
            $$"""{ "reportId": "{{Guid.NewGuid()}}", "counters": { "games": 1 }, "ruleCoins": 40, "ruleXp": 90 }""", WebJson)!;

        var body = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(controller.Report(account.Id, request)).Value, WebJson);

        Assert.Equal(40, body.GetProperty("coins").GetProperty("rules").GetInt64());
        Assert.Equal(90, body.GetProperty("xp").GetProperty("rules").GetInt64());
    }

    /// <summary>A kept life that ends for good sends its report as a game server would: what the rules gave in it is paid by the same rule.</summary>
    [Fact]
    public void AKeptLifeEndedForGood_PaysTheRulesOfItsReport()
    {
        var account = Player();
        var kept = new KeptLifeService(new MemoryKeptLifeStore(), null, _achievements, _time);
        var owner = KeptLifeRules.OwnerOf(account.Id, null);
        var report = new KeptLifeReport { ReportId = Guid.NewGuid(), Counters = Life(), RuleCoins = 5000, RuleXp = 70 };
        kept.Keep(new KeptLifeDeposit(owner, KeptLifeRules.OpenOrigin, KeptLifeKinds.Paused, KeptLifeCodec.Write(new KeptLife { Score = 10, Paused = true }), account.Id, report));

        Assert.True(kept.Discard(owner));

        Assert.Equal(RuleMechanicLimits.MaxCoinsPerLife, _cosmetics.WalletOf(account.Id).Coins);
        Assert.Equal(70 + RuleDefaults.Xp.Daily, _progression.StandingOf(account.Id).Xp);
    }

    [Fact]
    public void WhatWasPaidToday_IsCountedAcrossAccounts_WithThoseAtTheCap()
    {
        var first = Player();
        var second = Player();
        for (var life = 0; life < 5; life++) Report(first, 200, 400);
        Report(second, 30, 70);

        Assert.Equal(new RulePaidCount(2, 1030, 1), _cosmetics.RuleCoinsPaidToday());
        Assert.Equal(new RulePaidCount(2, 2070, 1), _progression.RuleXpPaidToday());
        _time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(new RulePaidCount(0, 0, 0), _cosmetics.RuleCoinsPaidToday());
    }

    [Fact]
    public async Task TheMcpTool_TellsTheCapsAndWhatWasPaidToday_AndNoAccount()
    {
        await using var host = await McpTestHost.StartAsync();
        var account = new Account(Guid.NewGuid(), "Vini", 4242, Account.NoPhrase, DateTimeOffset.UtcNow, []);
        Assert.True(host.Services.GetRequiredService<IAccountStore>().TryAdd(account));
        host.Services.GetRequiredService<AchievementService>().Report(account.Id, Guid.NewGuid(), Life(), null, 30, 70);
        await using var client = await host.ClientAsync(McpTestHost.ReadKey);

        var text = McpTestHost.TextOf(await client.CallToolAsync("rule_rewards", new Dictionary<string, object?>()));
        var json = JsonDocument.Parse(text).RootElement;

        var caps = json.GetProperty("caps");
        Assert.Equal(RuleMechanicLimits.MaxCoinsPerLife, caps.GetProperty("coinsPerLife").GetInt64());
        Assert.Equal(RuleMechanicLimits.MaxCoinsPerAccountDay, caps.GetProperty("coinsPerAccountDay").GetInt64());
        Assert.Equal(RuleMechanicLimits.MaxXpPerLife, caps.GetProperty("xpPerLife").GetInt64());
        Assert.Equal(RuleMechanicLimits.MaxXpPerAccountDay, caps.GetProperty("xpPerAccountDay").GetInt64());
        var today = json.GetProperty("today");
        Assert.Equal((1, 30L), (today.GetProperty("coins").GetProperty("accounts").GetInt32(), today.GetProperty("coins").GetProperty("paid").GetInt64()));
        Assert.Equal((1, 70L), (today.GetProperty("xp").GetProperty("accounts").GetInt32(), today.GetProperty("xp").GetProperty("paid").GetInt64()));
        Assert.DoesNotContain(account.Id.ToString(), text);
        Assert.DoesNotContain("Vini", text);
    }
}

/// <summary>What was paid of the rules a day is kept with the wallet and the progress in the database.</summary>
public sealed class EfRuleRewardsTests : IDisposable
{
    private readonly PersistenceTestHost _host = new();
    private readonly Guid _account = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 3);

    public void Dispose() => _host.Dispose();

    [Fact]
    public void TheWallet_KeepsTheRulesCoinsOfItsDay()
    {
        var store = new EfWalletStore(_host.Factory);
        store.Change(_account, kept => kept with { Coins = 50, RuleCoinsOn = Day, RuleCoinsToday = 50 });

        var after = store.Change(_account, kept => kept with { Coins = kept.Coins + 20, RuleCoinsToday = kept.RuleCoinsToday + 20 });

        Assert.Equal((70L, Day, 70L), (after.Coins, after.RuleCoinsOn, after.RuleCoinsToday));
        var read = new EfWalletStore(_host.Factory).Get(_account);
        Assert.Equal((70L, (DateOnly?)Day, 70L), (read.Coins, read.RuleCoinsOn, read.RuleCoinsToday));
        Assert.Equal(new RulePaidCount(1, 70, 0), store.RuleCoinsPaidOn(Day, 1000));
        Assert.Equal(new RulePaidCount(1, 70, 1), store.RuleCoinsPaidOn(Day, 70));
        Assert.Equal(new RulePaidCount(0, 0, 0), store.RuleCoinsPaidOn(Day.AddDays(1), 1000));
    }

    [Fact]
    public void TheProgress_KeepsTheRulesExperienceOfItsDay()
    {
        var store = new EfProgressStore(_host.Factory);
        store.Change(_account, _ => new Progress(300, Day, Day, 120));

        Assert.Equal(new Progress(300, Day, Day, 120), new EfProgressStore(_host.Factory).Get(_account));
        Assert.Equal(new RulePaidCount(1, 120, 0), store.RuleXpPaidOn(Day, 2000));
    }
}
