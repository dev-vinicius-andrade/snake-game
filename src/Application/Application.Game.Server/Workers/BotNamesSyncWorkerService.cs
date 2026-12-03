using Domain.Game.Rules;
using Domain.Game.Settings;
using Library.Commons.Game.Domain.Interfaces.Services;

namespace Application.Game.Server.Workers;

/// <summary>
/// Asks the manager, at the start and every few minutes, which of the names bots play under are the name of the account of a person, and
/// keeps them in <see cref="ReservedNames"/>: a bot never plays under the name of a real player. For the other names it asks for the
/// accounts bots play on (<see cref="BotAccounts"/>), which the manager makes when missing. While the manager does not answer, what was
/// known stays.
/// The bot settings are read live (the settings group bots): while bots are off, nothing is asked.
/// </summary>
public class BotNamesSyncWorkerService(IManagementApiService management, LiveSettings<BotOptions> options, ReservedNames reserved, Serilog.ILogger logger, BotAccounts? accounts = null) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private int _usedUp;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            if (options.Current.Enabled) await SyncAsync();
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task SyncAsync()
    {
        try
        {
            // As many names more as were used up by bots that stopped playing, so there are always as many to play under.
            var names = options.Current.NamePool(_usedUp).ToArray();
            var inUse = await management.GetNamesInUseAsync(names);
            if (inUse is not null) reserved.Set(inUse);
            if (accounts is null) return;
            var roster = await management.EnsureBotAccountsAsync(names.Where(name => !reserved.Contains(name)).ToArray());
            if (roster is null) return;
            // The name of a bot that stopped is never played under again: it is the name of a player that quit.
            reserved.Set((inUse ?? []).Concat(roster.Retired));
            accounts.Set(roster.Accounts, names, roster.Looks, roster.Skills);
            _usedUp = roster.Retired.Count;
        }
        catch (Exception exception)
        {
            logger.Warning(exception, "Could not ask which bot names accounts have");
        }
    }
}
