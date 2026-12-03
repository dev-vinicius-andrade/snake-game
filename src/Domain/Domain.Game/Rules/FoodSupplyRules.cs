namespace Domain.Game.Rules;

/// <summary>
/// How fast a room is given food (<see cref="FoodOptions"/>). By default a room of 50 foods gets one a second; a larger room holds more and
/// gets them as much faster, so a stretch of it that was eaten bare grows back as fast in a big room as in a small one.
/// </summary>
public static class FoodSupplyRules
{
    private static readonly FoodOptions Defaults = new();

    /// <summary>
    /// How many foods to add in one pass to a room that holds <paramref name="inRoom"/> of at most <paramref name="maxFoods"/>: the refill formula
    /// of <paramref name="options"/> (the defaults when left out), never more than the room is missing.
    /// </summary>
    public static int FoodsToAdd(int maxFoods, int inRoom, FoodOptions? options = null)
    {
        var missing = maxFoods - inRoom;
        if (missing <= 0) return 0;
        var aPass = FoodFormulas.Refill.Evaluate(options ?? Defaults, new FoodRefillInputs(Math.Max(0, maxFoods), Math.Max(0, inRoom)));
        return (int)Math.Min(missing, aPass);
    }
}
