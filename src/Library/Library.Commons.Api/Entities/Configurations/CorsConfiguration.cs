using Library.Commons.Api.Contants;

namespace Library.Commons.Api.Entities.Configurations;

public class CorsConfiguration
{
    public bool AllowAll { get; set; } = true;
    public string PolicyName { get; set; } = CorsPolicyNames.DefaultCorsPolicy;
    public List<string> AllowedMethods { get; set; } = new();
    public List<string> AllowedOrigins { get; set; } = new();
    /// <summary>
    /// Origins let in when <see cref="AllowAll"/> is off, where a host may start with <c>*.</c> (<c>https://*.itch.zone</c>).
    /// Empty by default. See <see cref="Library.Commons.Api.Cors.OriginPatterns"/> and docs/ITCH.md.
    /// </summary>
    public List<string> AllowedOriginPatterns { get; set; } = new();
    public List<string> AllowedCredentials { get; set; } = new();
    public List<string> AllowedHeaders { get; set; } = new();
}