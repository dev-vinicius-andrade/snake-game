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

    [Fact]
    public void TheVaultIsOn_AndTheMazeOff()
    {
        var options = Shipped().GetSection(WorldEventOptions.SectionName).Get<WorldEventOptions>()!;

        Assert.True(options.Vault.Enabled);
        Assert.False(options.Maze.Enabled);
        Assert.Equal((180, 420, 90, 40, 60), (options.Vault.MinIntervalSeconds, options.Vault.MaxIntervalSeconds, options.Vault.LifetimeSeconds, options.Vault.HitPoints, options.Vault.Size));
        Assert.Equal((160L, 15, 2), (options.Vault.PotMass, options.Vault.FoodsCredit, options.Vault.MinPlayers));
    }
}
