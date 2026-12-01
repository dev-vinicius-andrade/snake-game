namespace Domain.Game.Rules;

/// <summary>The hit points one snake took off a vault.</summary>
public readonly record struct VaultDamage(Guid Snake, int Hits);

/// <summary>The mass one snake gets from the pot of a vault that was opened.</summary>
public readonly record struct VaultShare(Guid Snake, long Mass);

/// <summary>How the pot of a vault is shared out among the snakes that damaged it. Pure.</summary>
public static class VaultPot
{
    /// <summary>
    /// Shares <paramref name="pot"/> mass in proportion to the hits each snake landed, in whole mass. Each gets its share rounded down; the
    /// few left over by the rounding (fewer than there are snakes) go one each to the shares that lost most to it, then to the snake with more
    /// hits, then to the one earlier in <paramref name="damage"/> (the order of the first hit). The shares always add up to the whole pot,
    /// so the rounding makes and loses nothing. One share per entry, in the same order; a snake with no hits gets nothing.
    /// </summary>
    public static IReadOnlyList<VaultShare> Split(long pot, IReadOnlyList<VaultDamage> damage)
    {
        ArgumentNullException.ThrowIfNull(damage);
        var total = damage.Sum(entry => (long)Math.Max(0, entry.Hits));
        if (pot <= 0 || total == 0) return damage.Select(entry => new VaultShare(entry.Snake, 0)).ToArray();

        var masses = new long[damage.Count];
        var remainders = new long[damage.Count];
        for (var index = 0; index < damage.Count; index++)
        {
            var exact = pot * Math.Max(0, damage[index].Hits);
            masses[index] = exact / total;
            remainders[index] = exact % total;
        }
        var left = pot - masses.Sum();
        var order = Enumerable.Range(0, damage.Count)
            .Where(index => damage[index].Hits > 0)
            .OrderByDescending(index => remainders[index])
            .ThenByDescending(index => damage[index].Hits)
            .ThenBy(index => index);
        foreach (var index in order.Take((int)left)) masses[index]++;
        return damage.Select((entry, index) => new VaultShare(entry.Snake, masses[index])).ToArray();
    }
}
