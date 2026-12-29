using HarmonyLib;
using Torpedia;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// What a device is doing, as far as it decides whether the device is idle.
/// </summary>
/// <param name="Busy">It has an operator in place.</param>
/// <param name="Throttle">The vessel's throttle is not zero.</param>
/// <param name="HelmManned">The vessel's helm is on and has its helmsman in place.</param>
/// <param name="Pumping">It is a ballast tank that is not at its target.</param>
/// <param name="SprinklerPump">It is a pump that feeds sprinklers.</param>
/// <param name="Fire">Something aboard its vessel is burning.</param>
internal readonly record struct DeviceUse(
    bool Busy = false, bool Throttle = false, bool HelmManned = false, bool Pumping = false,
    bool SprinklerPump = false, bool Fire = false);

/// <summary>
/// An idle device stays on and draws its standby power in place of its base draw. The game adds
/// <see cref="PoweredDevice.PowerDueToDeviceBeingUsed"/> to the base draw and never makes it negative, so standby is
/// held there as a negative offset, which every reader of the power usage then sees.
/// </summary>
public static class Standby
{
    // The game devices that have an idle state. Exact types, so that another mod's subclass is left alone unless it
    // implements IAutomatable.
    private static readonly HashSet<Type> _types =
    [
        typeof(ManufacturingDevice), typeof(Stove), typeof(OxygenStation), typeof(FirstAidStation), typeof(Helm),
        typeof(DefenceTurret), typeof(TorpedoTube), typeof(Propulsion), typeof(DivingPlane), typeof(WaterPump),
        typeof(BuoyancyTank),
    ];

    /// <summary>
    /// Declares the game devices that draw more than the default in standby: each has a lit screen.
    /// </summary>
    internal static void RegisterGameDevices()
    {
        AutomationRegistry.SetStandbyPower("Helm", 0.5f);
        AutomationRegistry.SetStandbyPower("Fabricator", 0.5f);
        AutomationRegistry.SetStandbyPower("FirstAidStation", 0.5f);
    }

    internal static bool IsIdle(Type type, DeviceUse use) =>
        type == typeof(ManufacturingDevice) || type == typeof(Stove) || type == typeof(OxygenStation) || type == typeof(FirstAidStation)
            || type == typeof(Helm) || type == typeof(DefenceTurret) || type == typeof(TorpedoTube) ? !use.Busy
        : type == typeof(Propulsion) ? !use.Throttle
        : type == typeof(DivingPlane) ? !use.HelmManned
        // A sprinkler needs its pump on and powered, whatever the pump draws. A drain pump works whenever it is on.
        : type == typeof(WaterPump) ? use.SprinklerPump && !use.Fire
        : type == typeof(BuoyancyTank) && !use.Busy && !use.Pumping;

    /// <summary>
    /// The draw in standby of a device of the def <paramref name="defId"/>.
    /// </summary>
    internal static float Level(string defId, IAutomatable? own) =>
        MathF.Max(0f, own?.StandbyPower ?? AutomationRegistry.GetStandbyPower(defId));

    /// <summary>
    /// The draw due to use that a device is to have. A negative <paramref name="fromUse"/> is an earlier standby
    /// offset. A device that draws for its use, or whose base draw is no higher than its standby level, gets none.
    /// </summary>
    internal static float FromUse(float fromUse, float baseDraw, float level, bool standby)
    {
        var use = MathF.Max(0f, fromUse);
        return standby && use == 0f && level < baseDraw ? level - baseDraw : use;
    }

    /// <summary>
    /// Whether <paramref name="device"/> has a task, from the moment it calls for crew, or an operator in place.
    /// </summary>
    public static bool InUse(PoweredDevice device) => device.Task is not null || device is IOperatorAssignable { IsOperated: true };

    // Most devices have no idle state, and leave at the first test.
    private static bool Idle(PoweredDevice device) => device switch
    {
        IAutomatable automatable => automatable.IsIdle && automatable.CanAutomate,
        _ => _types.Contains(device.GetType()) && IsIdle(device.GetType(), new DeviceUse(
            // Not InUse: a device has a task from the moment it calls for crew, which may be long before anyone comes.
            Busy: device is IOperatorAssignable { IsOperated: true },
            Throttle: device.Parent is Submarine { Throttle: not 0f },
            HelmManned: device.Parent is Submarine { Helm: { IsOn: true, IsOperated: true } },
            Pumping: device is BuoyancyTank { IsIdle: false },
            SprinklerPump: device is WaterPump { SprinklerPump: true },
            Fire: device is WaterPump { SprinklerPump: true, Parent.BurningCellCount: > 0 })),
    };

    // Asked on every power tick, so that a device leaves standby as soon as it is used.
    internal static void Apply(PoweredDevice device)
    {
        var standby = device.IsOn && device.CanTogglePower && !device.IsLocked && Idle(device) && PowerControl.Manages(device);
        if (standby || device.PowerDueToDeviceBeingUsed < 0f)
        {
            device.PowerDueToDeviceBeingUsed = FromUse(
                device.PowerDueToDeviceBeingUsed, device.BasePowerUsage,
                Level(device.PoweredDeviceDef.Id, device as IAutomatable), standby);
        }
    }
}

// Every device class that sets its draw for use in its power tick does so before this.
[HarmonyPatch(typeof(PoweredDevice), nameof(PoweredDevice.OnPowerTick))]
internal static class StandbyPowerTick
{
    private static void Prefix(PoweredDevice __instance) => Standby.Apply(__instance);
}

// An engine sets its draw for use every frame, so that the offset would not last between power ticks.
[HarmonyPatch(typeof(Propulsion), nameof(Propulsion.EachFixedFrame))]
internal static class StandbyEngineFrame
{
    private static void Postfix(Propulsion __instance) => Standby.Apply(__instance);
}
