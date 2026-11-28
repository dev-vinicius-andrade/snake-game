using Domain.Game.Rules;
using Microsoft.Extensions.Configuration;

namespace Application.Game.Server.Tests;

/// <summary>The appsettings.json the server ships with must start: a number the rules refuse stops the server at start-up.</summary>
public sealed class ShippedConfigurationTests
{
    private static IConfiguration Shipped()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(PathIn(folder)))
            folder = folder.Parent;
        Assert.NotNull(folder);
        return new ConfigurationBuilder().AddJsonFile(PathIn(folder)).Build();
    }

    private static string PathIn(DirectoryInfo folder)
        => Path.Combine(folder.FullName, "Application", "Application.Game.Server", "Configurations", "appsettings.json");

    [Fact]
    public void TheWorldEvents_AreAcceptedByTheRules()
    {
        var options = Shipped().GetSection(WorldEventOptions.SectionName).Get<WorldEventOptions>();

        Assert.NotNull(options);
        Assert.Null(Record.Exception(() => new WorldEventRules(options)));
    }
}
