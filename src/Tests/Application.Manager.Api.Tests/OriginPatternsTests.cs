using Library.Commons.Api.Cors;
using Library.Commons.Api.Entities.Configurations;

namespace Application.Manager.Api.Tests;

public class OriginPatternsTests
{
    [Theory]
    [InlineData("https://html-classic.itch.zone", "https://html-classic.itch.zone")]
    [InlineData("https://HTML-Classic.Itch.Zone", "https://html-classic.itch.zone")]
    [InlineData("https://html-classic.itch.zone", "https://html-classic.itch.zone/")]
    [InlineData("https://v6p9d9t4.ssl.hwcdn.net", "https://*.hwcdn.net")]
    [InlineData("https://abc123.itch.zone", "https://*.itch.zone")]
    [InlineData("https://a.b.itch.zone", "https://*.itch.zone")]
    [InlineData("https://abc123.itch.zone", "*.itch.zone")]
    [InlineData("http://localhost:5143", "http://localhost:5143")]
    [InlineData("https://abc.itch.zone:443", "https://*.itch.zone")]
    public void An_origin_that_fits_a_pattern_is_allowed(string origin, string pattern)
        => Assert.True(OriginPatterns.Matches(origin, pattern));

    [Theory]
    [InlineData("https://itch.zone", "https://*.itch.zone")]
    [InlineData("https://evilitch.zone", "https://*.itch.zone")]
    [InlineData("https://itch.zone.evil.com", "https://*.itch.zone")]
    [InlineData("http://abc.itch.zone", "https://*.itch.zone")]
    [InlineData("http://abc.itch.zone", "*.itch.zone")]
    [InlineData("https://abc.itch.zone:8443", "https://*.itch.zone")]
    [InlineData("http://localhost:5144", "http://localhost:5143")]
    [InlineData("https://html-classic.itch.zone", "https://other.itch.zone")]
    [InlineData("https://anything.example", "*")]
    [InlineData("https://anything.example", "https://*")]
    [InlineData("https://anything.example", "*.")]
    [InlineData("https://a.zone", "https://*.zone")]
    [InlineData("https://abc.itch.zone", "")]
    [InlineData("https://abc.itch.zone", "   ")]
    [InlineData("https://abc.itch.zone", "https://abc.*.zone")]
    [InlineData("", "https://*.itch.zone")]
    [InlineData("null", "https://*.itch.zone")]
    [InlineData("not an origin", "https://*.itch.zone")]
    [InlineData("ftp://abc.itch.zone", "ftp://*.itch.zone")]
    [InlineData("https://abc.itch.zone/path", "https://*.itch.zone")]
    public void Anything_else_is_not(string origin, string pattern)
        => Assert.False(OriginPatterns.Matches(origin, pattern));

    [Fact]
    public void Any_pattern_of_a_list_will_do_and_an_empty_list_allows_nothing()
    {
        var patterns = new[] { "https://html-classic.itch.zone", "https://*.hwcdn.net" };

        Assert.True(OriginPatterns.Matches("https://v6p9d9t4.ssl.hwcdn.net", patterns));
        Assert.False(OriginPatterns.Matches("https://example.com", patterns));
        Assert.False(OriginPatterns.Matches("https://example.com", Array.Empty<string>()));
        Assert.False(OriginPatterns.Matches("https://example.com", (IEnumerable<string>?)null));
    }
}

public class CorsPolicyFromConfigurationTests
{
    [Fact]
    public void AllowAll_stays_what_it_was_any_origin_with_credentials()
    {
        var policy = CorsPolicies.FromConfiguration(new CorsConfiguration { AllowAll = true });

        Assert.True(policy.IsOriginAllowed("https://anything.example"));
        Assert.True(policy.SupportsCredentials);
        Assert.True(policy.AllowAnyHeader);
        Assert.True(policy.AllowAnyMethod);
    }

    [Fact]
    public void The_default_configuration_is_still_allow_all()
        => Assert.True(new CorsConfiguration().AllowAll);

    [Fact]
    public void Without_allow_all_only_the_listed_origins_and_patterns_get_in()
    {
        var policy = CorsPolicies.FromConfiguration(new CorsConfiguration
        {
            AllowAll = false,
            AllowedOrigins = ["https://snake.example.com"],
            AllowedOriginPatterns = ["https://*.itch.zone", "https://*.hwcdn.net"],
        });

        Assert.True(policy.IsOriginAllowed("https://snake.example.com"));
        Assert.True(policy.IsOriginAllowed("https://html-classic.itch.zone"));
        Assert.True(policy.IsOriginAllowed("https://v6p9d9t4.ssl.hwcdn.net"));
        Assert.False(policy.IsOriginAllowed("https://evil.example"));
        Assert.False(policy.IsOriginAllowed("https://itch.zone"));
        // SignalR and the account calls send credentials; that is only safe because the origins are a fixed list.
        Assert.True(policy.SupportsCredentials);
        Assert.False(policy.AllowAnyOrigin);
    }

    [Fact]
    public void Without_allow_all_and_with_no_origins_nothing_from_another_origin_gets_in()
    {
        var policy = CorsPolicies.FromConfiguration(new CorsConfiguration { AllowAll = false });

        Assert.False(policy.IsOriginAllowed("https://html-classic.itch.zone"));
        Assert.False(policy.AllowAnyOrigin);
    }

    [Fact]
    public void Empty_header_and_method_lists_mean_any_so_signalr_gets_through()
    {
        var policy = CorsPolicies.FromConfiguration(new CorsConfiguration { AllowAll = false, AllowedOriginPatterns = ["https://*.itch.zone"] });

        Assert.True(policy.AllowAnyHeader);
        Assert.True(policy.AllowAnyMethod);
    }

    [Fact]
    public void Listed_headers_and_methods_are_kept()
    {
        var policy = CorsPolicies.FromConfiguration(new CorsConfiguration
        {
            AllowAll = false,
            AllowedOriginPatterns = ["https://*.itch.zone"],
            AllowedHeaders = ["authorization"],
            AllowedMethods = ["GET"],
        });

        Assert.Equal(["authorization"], policy.Headers);
        Assert.Equal(["GET"], policy.Methods);
    }
}
