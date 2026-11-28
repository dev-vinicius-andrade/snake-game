namespace Domain.Game.Rules;

/// <summary>
/// How fast a room is given food. A room of 50 foods gets one a second; a larger room holds more and gets them as much faster, so a
/// stretch of it that was eaten bare grows back as fast in a big room as in a small one.
/// </summary>
public static class FoodSupplyRules
{
    /// <summary>A room is given one food a pass (a second) for every this many it can hold.</summary>
    public const int FoodsHeldPerFoodAPass = 50;

    /// <summary>How many foods to add in one pass to a room that holds <paramref name="inRoom"/> of at most <paramref name="maxFoods"/>.</summary>
    public static int FoodsToAdd(int maxFoods, int inRoom)
    {
        var missing = maxFoods - inRoom;
        if (missing <= 0) return 0;
        var aPass = Math.Max(1, (int)Math.Ceiling(maxFoods / (double)FoodsHeldPerFoodAPass));
        return Math.Min(missing, aPass);
    }
}
