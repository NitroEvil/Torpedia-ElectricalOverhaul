using Torpedia;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// Which devices this library manages the power of. On the player's submarine idle devices draw standby power and
/// generators follow demand. Every other vessel runs as the game has it.
/// </summary>
public static class PowerControl
{
    internal static Action<string> Log { get; set; } = _ => { };

    /// <summary>
    /// Whether <paramref name="device"/> is drawing its standby power now.
    /// </summary>
    public static bool IsInStandby(PoweredDevice device) => device.IsOnAndPowered && device.PowerDueToDeviceBeingUsed < 0f;

    /// <summary>
    /// Whether the power of <paramref name="device"/> is managed.
    /// </summary>
    public static bool Manages(PoweredDevice device) => device.Parent is { } vessel && vessel == GameManager.PlayerSubmarine;
}
