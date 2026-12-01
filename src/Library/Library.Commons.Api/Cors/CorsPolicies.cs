using Library.Commons.Api.Entities.Configurations;
using Microsoft.AspNetCore.Cors.Infrastructure;

namespace Library.Commons.Api.Cors;

/// <summary>The CORS policy a <see cref="CorsConfiguration"/> stands for.</summary>
public static class CorsPolicies
{
    /// <summary>Any origin, header and method, with credentials. What <c>AllowAll</c> (the default) has always meant.</summary>
    public static CorsPolicy AllowAll()
        => new CorsPolicyBuilder()
            .AllowAnyMethod()
            .AllowAnyHeader()
            .SetIsOriginAllowed(_ => true)
            .AllowCredentials()
            .Build();

    /// <summary>
    /// With <c>AllowAll</c> off: only the origins in <c>AllowedOrigins</c> and <c>AllowedOriginPatterns</c> (see
    /// <see cref="OriginPatterns"/>), with credentials (SignalR and the account calls use them), so the list is the only way in.
    /// Empty header or method lists mean any.
    /// </summary>
    public static CorsPolicy FromConfiguration(CorsConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.AllowAll) return AllowAll();

        var patterns = configuration.AllowedOrigins.Concat(configuration.AllowedOriginPatterns).ToArray();
        var builder = new CorsPolicyBuilder()
            .SetIsOriginAllowed(origin => OriginPatterns.Matches(origin, patterns))
            .AllowCredentials();
        if (configuration.AllowedHeaders.Count == 0) builder.AllowAnyHeader();
        else builder.WithHeaders(configuration.AllowedHeaders.ToArray());
        if (configuration.AllowedMethods.Count == 0) builder.AllowAnyMethod();
        else builder.WithMethods(configuration.AllowedMethods.ToArray());
        return builder.Build();
    }
}
