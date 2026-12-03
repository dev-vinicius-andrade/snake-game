using Library.Commons.Game.Domain.Interfaces.Services;

namespace Domain.Game.Services;
internal class TickRateService: ITickRateService
{
    /// <summary>
    /// Steps of the simulation a second. Engine timing, not a game rule: the clients interpolate between snapshots made at this rate, and the rules
    /// that depend on time read it in seconds, so it is fixed in code.
    /// </summary>
    public const double TicksPerSecond = 60;

    public TimeSpan TickRate { get; }
    public TickRateService()
    {
        TickRate = TimeSpan.FromMilliseconds(1000 / TicksPerSecond);
    }

}
