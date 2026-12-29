using System.Runtime.CompilerServices;
using HarmonyLib;
using Torpedia;
using Torpedia.App;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// Runs a generator at the output its cable networks can take, burning fuel in proportion. One on
/// another vessel runs as the game has it.
/// </summary>
[HarmonyPatch(typeof(SolidFuelEngine), "ProducePowerAndAddToNetwork")]
public static class Throttle
{
    private sealed class State
    {
        public long Tick = -1;
        public float Share;
        public float Smoothed;
    }

    // Every generator of a network takes the share worked out at the first call of the game tick, before any of them
    // has added its power.
    private static readonly ConditionalWeakTable<CableNetwork, State> _networks = [];

    private static readonly ConditionalWeakTable<SolidFuelEngine, State> _engines = [];

    private static readonly Action<SolidFuelEngine, float> _addPower =
        AccessTools.MethodDelegate<Action<SolidFuelEngine, float>>(AccessTools.Method(typeof(SolidFuelEngine), "AddPowerToNetwork"));

    // What the engine added at its last power tick.
    private static readonly AccessTools.FieldRef<SolidFuelEngine, float> _lastPower =
        AccessTools.FieldRefAccess<SolidFuelEngine, float>("_currentPowerValue");

    /// <summary>
    /// The share of full output <paramref name="engine"/> burns fuel for, smoothed for one that follows demand.
    /// </summary>
    internal static float BurnShare(SolidFuelEngine engine) =>
        !engine.ProducingPower ? 0f
        : PowerControl.Manages(engine) && _engines.TryGetValue(engine, out var state) ? state.Smoothed
        : LastShare(engine);

    /// <summary>
    /// The share of full output <paramref name="engine"/> ran at in its last power tick.
    /// </summary>
    public static float LastShare(SolidFuelEngine engine) => GeneratorPower.ShareOf(_lastPower(engine), engine.PowerPerTick);

    /// <summary>
    /// The power <paramref name="engine"/> delivers in a game tick.
    /// </summary>
    internal static float Delivered(SolidFuelEngine engine) =>
        engine.ProducingPower ? GeneratorPower.PowerTicksPerGameTick * _lastPower(engine) : 0f;

    private static bool Prefix(SolidFuelEngine __instance)
    {
        if (!PowerControl.Manages(__instance))
        {
            return true;
        }

        var now = GridTickManager.Ticks;
        var state = _engines.GetOrCreateValue(__instance);
        if (state.Tick != now)
        {
            state.Share = ShareFor(__instance, now);
            // The average starts over after a gap, as after the engine was off.
            state.Smoothed = state.Tick == now - 1 ? GeneratorPower.Average(state.Smoothed, state.Share) : state.Share;
            state.Tick = now;
        }

        __instance.PoweredTicks -= state.Share;
        _addPower(__instance, state.Share);
        return false;
    }

    // The largest share among the engine's networks that have a battery.
    private static float ShareFor(SolidFuelEngine engine, long now)
    {
        float? largest = null;
        foreach (var network in engine.ConnectedCableNetworks)
        {
            if (network.BatteryList.Count == 0)
            {
                continue;
            }

            var state = _networks.GetOrCreateValue(network);
            if (state.Tick != now)
            {
                state.Share = NetworkShare(network);
                state.Tick = now;
            }

            largest = MathF.Max(largest ?? 0f, state.Share);
        }

        return largest ?? (GameManager.IsDocked ? 0f : 1f);
    }

    private static float NetworkShare(CableNetwork network) => GeneratorPower.Share(
        GameManager.IsDocked,
        [.. network.BatteryList.Select(b => new BatteryCharge(b.ReferenceId, b.GetCurrentCharge, b.MaxCharge, b.IsSupplying))],
        network.TempCharge,
        network.PowerGenerators.OfType<SolidFuelEngine>().Select(engine => new GeneratorOutput(
            // An engine on several networks splits its output between them.
            engine.PowerPerTick / engine.ConnectedCableNetworks.Count,
            // The game runs a reactor that needs repair, though it does not count as producing.
            engine.ProducingPower || engine is Reactor { IsPowered: true })));
}
