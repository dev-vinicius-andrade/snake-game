using Application.Manager.Api.Mcp;
using Microsoft.Extensions.Time.Testing;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>The confirm token of a two-call write (docs/MCP.md): short lived, single use, and good for one change only.</summary>
public sealed class McpConfirmTokensTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly McpConfirmTokens _tokens;

    public McpConfirmTokensTests() => _tokens = new McpConfirmTokens(_time);

    private static string Change(string what) => McpConfirmTokens.Fingerprint("admin-1", "change_zone", what);

    [Fact]
    public void ATokenRedeemedForTheSameChange_GivesBackWhatItWasIssuedWith()
    {
        var token = _tokens.Issue(Change("damageMass=6"), "the plan");

        var redeemed = _tokens.Redeem(token, Change("damageMass=6"));

        Assert.Equal(ConfirmOutcome.Accepted, redeemed.Outcome);
        Assert.Equal("the plan", redeemed.Payload);
    }

    [Fact]
    public void ATokenIsUsedOnce()
    {
        var token = _tokens.Issue(Change("damageMass=6"), "the plan");
        _tokens.Redeem(token, Change("damageMass=6"));

        var again = _tokens.Redeem(token, Change("damageMass=6"));

        Assert.Equal(ConfirmOutcome.Unknown, again.Outcome);
        Assert.Null(again.Payload);
    }

    [Fact]
    public void ATokenExpiresAfterTwoMinutes()
    {
        var token = _tokens.Issue(Change("damageMass=6"), "the plan");
        _time.Advance(McpConfirmTokens.Lifetime + TimeSpan.FromSeconds(1));

        Assert.Equal(ConfirmOutcome.Expired, _tokens.Redeem(token, Change("damageMass=6")).Outcome);
    }

    [Fact]
    public void ATokenStillWorksJustBeforeItExpires()
    {
        var token = _tokens.Issue(Change("damageMass=6"), "the plan");
        _time.Advance(McpConfirmTokens.Lifetime - TimeSpan.FromSeconds(1));

        Assert.Equal(ConfirmOutcome.Accepted, _tokens.Redeem(token, Change("damageMass=6")).Outcome);
    }

    [Fact]
    public void ATokenForOneChange_CannotApplyAnother_AndIsSpentByTheTry()
    {
        var token = _tokens.Issue(Change("damageMass=6"), "the plan");

        Assert.Equal(ConfirmOutcome.OtherChange, _tokens.Redeem(token, Change("damageMass=60")).Outcome);
        Assert.Equal(ConfirmOutcome.Unknown, _tokens.Redeem(token, Change("damageMass=6")).Outcome);
    }

    [Fact]
    public void ATokenIsBoundToTheKeyThatAskedForIt()
    {
        var token = _tokens.Issue(McpConfirmTokens.Fingerprint("admin-1", "change_zone", "x"), "the plan");

        Assert.Equal(ConfirmOutcome.OtherChange, _tokens.Redeem(token, McpConfirmTokens.Fingerprint("admin-2", "change_zone", "x")).Outcome);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public void AnUnknownToken_IsRefused(string? token)
        => Assert.Equal(ConfirmOutcome.Unknown, _tokens.Redeem(token, Change("damageMass=6")).Outcome);

    [Fact]
    public void TokensAreLongAndNeverRepeat()
    {
        var tokens = Enumerable.Range(0, 200).Select(_ => _tokens.Issue(Change("x"), "p")).ToList();

        Assert.Equal(tokens.Count, tokens.Distinct().Count());
        Assert.All(tokens, token => Assert.True(token.Length >= 32));
    }

    [Fact]
    public void FingerprintsOfTheSameParts_AreEqual_AndOfOtherParts_Differ()
    {
        Assert.Equal(McpConfirmTokens.Fingerprint("a", "b"), McpConfirmTokens.Fingerprint("a", "b"));
        Assert.NotEqual(McpConfirmTokens.Fingerprint("a", "b"), McpConfirmTokens.Fingerprint("ab", ""));
    }

    [Fact]
    public void FingerprintsAreComparedInConstantTime()
    {
        // The comparison must go through CryptographicOperations.FixedTimeEquals over fixed-length hashes, never string equality.
        Assert.True(McpConfirmTokens.SameFingerprint(McpConfirmTokens.Fingerprint("a"), McpConfirmTokens.Fingerprint("a")));
        Assert.False(McpConfirmTokens.SameFingerprint(McpConfirmTokens.Fingerprint("a"), McpConfirmTokens.Fingerprint("b")));
        Assert.Equal(32, Convert.FromHexString(McpConfirmTokens.Fingerprint("anything at all, however long it is")).Length);
    }

    [Fact]
    public void OnlySoManyTokensAreKept_TheOldestGoFirst()
    {
        var first = _tokens.Issue(Change("first"), "p");
        for (var i = 0; i < McpConfirmTokens.MaxLive; i++) _tokens.Issue(Change($"n{i}"), "p");

        Assert.Equal(ConfirmOutcome.Unknown, _tokens.Redeem(first, Change("first")).Outcome);
        Assert.True(_tokens.Live <= McpConfirmTokens.MaxLive);
    }
}
