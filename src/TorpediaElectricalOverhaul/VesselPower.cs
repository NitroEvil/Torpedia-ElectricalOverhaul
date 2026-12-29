using HarmonyLib;
using Torpedia;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// Corrects the power totals of the player's vessel after each game tick, for the vessel information and the battery dial.
/// The game counts a generator's rated output for one power tick, and a light once although it power ticks it twice.
/// </summary>
[HarmonyPatch(typeof(GridBase), nameof(GridBase.PostGameTick))]
internal static class VesselPower
{
    // Half a game second, so that the figures can be read.
    private const float _smoothingTicks = 5f;

    // Batteries hold their charge as a float, which is this coarse in a large one. Below it nothing is flowing.
    private const float _noise = 0.15f;

    private static GridBase? _vessel;

    /// <summary>
    /// The power the player's vessel uses, smoothed.
    /// </summary>
    public static float Draw { get; private set; }

    /// <summary>
    /// What the generators deliver beyond <see cref="Draw"/>, smoothed. Negative is taken from the batteries.
    /// </summary>
    public static float Surplus { get; private set; }

    /// <summary>
    /// What <paramref name="grid"/>'s generators that are on and able to run deliver at full output.
    /// </summary>
    public static float Capacity(GridBase grid) =>
        GeneratorPower.PowerTicksPerGameTick
        * grid.Devices.OfType<IPowerGenerator>().Where(generator => generator.ProducingPower).Sum(generator => generator.PowerPerTick);

    private static void Postfix(GridBase __instance)
    {
        if (__instance != GameManager.PlayerSubmarine)
        {
            return;
        }

        __instance.TotalPowerDraw += __instance.Lights.Sum(light => light.PowerUsage);
        __instance.MaxPowerDraw += __instance.Lights.Sum(light => light.RatedPowerUsage);
        var draw = __instance.TotalPowerDraw;
        var supply = WithoutNoise(__instance.Devices.Sum(Delivered), draw);
        __instance.TotalPowerProduction = supply;

        var step = __instance == _vessel ? 1f / _smoothingTicks : 1f;
        _vessel = __instance;
        Draw += (draw - Draw) * step;
        Surplus += (supply - draw - Surplus) * step;
    }

    internal static float WithoutNoise(float supply, float draw) => MathF.Abs(supply - draw) < _noise ? draw : supply;

    private static float Delivered(Device device) => device switch
    {
        SolidFuelEngine engine => Throttle.Delivered(engine),
        IPowerGenerator { ProducingPower: true } generator => GeneratorPower.PowerTicksPerGameTick * generator.PowerPerTick,
        _ => 0f,
    };
}
