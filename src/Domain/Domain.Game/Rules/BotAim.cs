using static Domain.Game.Rules.BotGeometry;

namespace Domain.Game.Rules;

/// <summary>
/// How a bot aims, as a person does: it leads a moving target by about the right amount (the better its aim, the closer to right), and its
/// hand is off by an error that shrinks with its skill and grows with the distance and with how fast the target turns. Pure: the random
/// numbers are the bot's own, passed in.
/// </summary>
public sealed class BotAim
{
    /// <summary>How much faster a boosting snake goes (docs/GAME_DESIGN.md, section 2).</summary>
    private const double BoostFactor = 1.8;
    /// <summary>The share of the error the sharpest aim keeps.</summary>
    private const double SharpestShare = 0.15;
    /// <summary>The share of the right lead the clumsiest aim takes; the sharpest takes all of it.</summary>
    private const double ClumsiestLead = 0.4;
    /// <summary>How much the lead of the clumsiest aim wanders either way, as a share of the right one.</summary>
    private const double LeadWobble = 0.2;

    private readonly double _maxError;

    public BotAim(BotOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _maxError = Radians(options.MaxAimErrorDegrees);
    }

    /// <summary>
    /// How far off a bot's aim is, in radians: about two shots in three land within it. At half the range of a shot the clumsiest bot errs
    /// by <see cref="BotOptions.MaxAimErrorDegrees"/>, the sharpest by 0.15 of it; a target twice as far doubles the part the distance adds,
    /// and one that turns half a turn a second doubles all of it.
    /// </summary>
    /// <param name="turnRate">How fast the target turns, in radians a second, as the bot saw it between two thoughts.</param>
    public double Error(BotSkill skill, double distance, double range, double turnRate)
        => _maxError
           * (1 - (1 - SharpestShare) * Math.Clamp(skill.Aim, 0, 1))
           * (0.5 + Math.Max(0, distance) / Math.Max(1, range))
           * (1 + Math.Abs(turnRate) / Math.PI);

    /// <summary>
    /// The heading to shoot along to hit the head of <paramref name="target"/>: where the bot judges it will be when the shot gets there,
    /// and off by the bot's error.
    /// </summary>
    public double AngleAt(BotView view, BotRival target, double turnRate, BotSkill skill, ref BotDice dice)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(skill);
        var delta = Delta(view, target.Head);
        var distance = Length(delta);
        var aim = Math.Clamp(skill.Aim, 0, 1);
        var lead = ClumsiestLead + (1 - ClumsiestLead) * aim + dice.Bell() * LeadWobble * (1 - aim);
        var flight = view.ShotSpeed > 0 ? distance / view.ShotSpeed : 0;
        var travel = view.Speed * (target.Boosting ? BoostFactor : 1) * flight * lead;
        var aimX = delta.X + Math.Cos(target.Heading) * travel;
        var aimY = delta.Y + Math.Sin(target.Heading) * travel;
        return Normalize(Math.Atan2(aimY, aimX) + dice.Bell() * Error(skill, distance, view.ShotRange, turnRate));
    }

    /// <summary>The heading to shoot along at something that stands still (the vault, the turret), off by the bot's error.</summary>
    public double AngleAt(BotView view, Point target, BotSkill skill, ref BotDice dice)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(skill);
        return Normalize(AngleTo(view, target) + dice.Bell() * Error(skill, Distance(view, target), view.ShotRange, 0));
    }

    /// <summary>
    /// The heading the bot believes it is shooting along: the one it has, off by its error at a quarter of the range (judging a line
    /// straight ahead is easier than leading a target), so it sometimes fires at what is not quite in line and holds fire at what is.
    /// </summary>
    public double Perceived(BotView view, BotSkill skill, ref BotDice dice)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(skill);
        return view.Heading + dice.Bell() * Error(skill, view.ShotRange / 4, view.ShotRange, 0);
    }
}
