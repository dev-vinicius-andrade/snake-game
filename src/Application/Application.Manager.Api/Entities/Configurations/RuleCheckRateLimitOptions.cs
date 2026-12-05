namespace Application.Manager.Api.Entities.Configurations;

/// <summary>
/// Rate limit for the rule mechanics check and evaluate endpoints (docs/RULE_MECHANICS.md). Per admin key, sliding window.
/// Bound at <c>RateLimiting:RuleCheck</c> in appsettings; defaults let a burst of editor saves through while stopping a runaway script.
/// </summary>
public sealed class RuleCheckRateLimitOptions
{
    public const string SectionName = "RateLimiting:RuleCheck";

    /// <summary>How many check/evaluate calls one key may make in the window.</summary>
    public int PermitLimit { get; set; } = 60;

    /// <summary>The window size in seconds.</summary>
    public int WindowSeconds { get; set; } = 60;
}