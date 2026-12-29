using Torpedia;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// A battery as the generator rules see it.
/// </summary>
internal readonly record struct BatteryCharge(long Id, double Charge, double Capacity, bool Supplying);

/// <summary>
/// A generator on a cable network, with the power it gives that network in one power tick at full output.
/// </summary>
internal readonly record struct GeneratorOutput(float PowerPerTick, bool Able);

/// <summary>
/// The arithmetic of generators that follow demand.
/// </summary>
public static class GeneratorPower
{
    /// <summary>
    /// How often the game power ticks a generator or a light in each game tick.
    /// </summary>
    public const int PowerTicksPerGameTick = 2;

    /// <summary>
    /// The smallest burn share that counts as burning.
    /// </summary>
    public const float IdleShare = 0.001f;

    private const float _gameTicksPerHour = 600f;

    // About 5 game seconds, which evens out devices that draw in bursts.
    private const float _averagedTicks = 50f;

    // More than a burst makes of the use of a vessel with its devices running.
    private const float _jump = 3f;

    /// <summary>
    /// The share of full output the generators of one cable network run at: what fills its batteries, over what the
    /// generators that can run give together. All of it when no battery supplies, as the loads then draw on
    /// the generators alone.
    /// </summary>
    /// <param name="docked">Whether the vessel is docked, where batteries fill for free.</param>
    /// <param name="batteries">Every battery of the network, supplying or not, since all of them are charged.</param>
    /// <param name="pooled">Power already added to the network in this game tick.</param>
    /// <param name="generators">The generators of the network.</param>
    internal static float Share(
        bool docked, IReadOnlyCollection<BatteryCharge> batteries, float pooled, IEnumerable<GeneratorOutput> generators)
    {
        if (docked)
        {
            return 0f;
        }

        if (!batteries.Any(battery => battery.Supplying))
        {
            return 1f;
        }

        var need = batteries.Sum(battery => battery.Capacity - battery.Charge) - pooled;
        var capacity = PowerTicksPerGameTick
            * generators.Where(generator => generator.Able).Sum(generator => (double)generator.PowerPerTick);
        return need <= 0 ? 0f : need >= capacity ? 1f : (float)(need / capacity);
    }

    /// <summary>
    /// The share of full output that <paramref name="power"/> is, 0 for a generator that gives none.
    /// </summary>
    internal static float ShareOf(float power, float powerPerTick) => powerPerTick > 0f ? power / powerPerTick : 0f;

    /// <summary>
    /// The running average of the share of full output, one game tick on. It starts over at a jump, such as when the
    /// batteries are full: the fuel time is its inverse and would take half a minute to follow.
    /// </summary>
    internal static float Average(float average, float share) =>
        share > average * _jump || share < average / _jump ? share : average + ((share - average) / _averagedTicks);

    /// <summary>
    /// The game ticks that <paramref name="ticks"/> fuel ticks last at <paramref name="share"/> of full output, or null
    /// when nothing is being burned.
    /// </summary>
    internal static float? FuelTime(float ticks, float share) =>
        ticks <= 0f ? 0f : share < IdleShare ? null : ticks / (PowerTicksPerGameTick * share);

    /// <summary>
    /// The game hours the fuel in the generators of <paramref name="grid"/> lasts at the rate it is burned, or null when
    /// none is burned or there is no generator.
    /// </summary>
    public static double? FuelHours(GridBase? grid)
    {
        var engines = grid?.Devices.OfType<SolidFuelEngine>().ToList() ?? [];
        return engines.Count == 0 ? null : FuelTime(engines.Sum(StoredTicks), engines.Sum(Throttle.BurnShare)) / _gameTicksPerHour;
    }

    /// <summary>
    /// The fuel ticks loaded into and stored in <paramref name="engine"/>.
    /// </summary>
    internal static float StoredTicks(SolidFuelEngine engine)
    {
        var ticks = Math.Max(0f, engine.PoweredTicks);
        foreach (var stack in engine.StoredItems.OfType<Resource>())
        {
            foreach (var fuel in engine.Fuels)
            {
                if (fuel.ResourceDef?.Hash == stack.DefHash)
                {
                    ticks += stack.Quantity * fuel.PowerTicks;
                    break;
                }
            }
        }

        return ticks;
    }
}
