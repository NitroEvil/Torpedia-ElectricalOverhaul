using Torpedia;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// How a value carried as a <see cref="double"/> is to be read.
/// </summary>
public enum ValueKind
{
    /// <summary>
    /// A quantity.
    /// </summary>
    Number,

    /// <summary>
    /// 0 is false, 1 is true.
    /// </summary>
    Bool,

    /// <summary>
    /// A zero-based index into <see cref="ParamSpec.Choices"/>.
    /// </summary>
    Choice,
}

/// <summary>
/// Describes a value so that UI can be drawn for it.
/// </summary>
/// <param name="Label">Name shown to the player.</param>
/// <param name="Kind">How the value is read.</param>
/// <param name="Unit">Unit shown after a number.</param>
/// <param name="Min">Lowest number offered.</param>
/// <param name="Max">Highest number offered.</param>
/// <param name="Choices">Option names when <paramref name="Kind"/> is <see cref="ValueKind.Choice"/>.</param>
public sealed record ParamSpec(
    string Label,
    ValueKind Kind,
    string Unit = "",
    double Min = 0,
    double Max = 0,
    IReadOnlyList<string>? Choices = null);

/// <summary>
/// A device the engine can act on. The engine keeps state per handle, so the same device must be given as
/// the same or an equal handle on every tick.
/// </summary>
public interface IDeviceHandle
{
    /// <summary>
    /// The game device, or null when there is none behind the handle, as in a unit test.
    /// </summary>
    PoweredDevice? Device { get; }
}

/// <summary>
/// What a signal, setting or command is being asked about.
/// </summary>
/// <param name="grid">The vessel the rules run for.</param>
/// <param name="handle">The device in question, or null for a vessel-wide read or action.</param>
public readonly struct RuleContext(GridBase? grid, IDeviceHandle? handle)
{
    /// <summary>
    /// The vessel the rules run for.
    /// </summary>
    public GridBase? Grid { get; } = grid;

    /// <summary>
    /// The handle of the device in question, or null for a vessel-wide read or action.
    /// </summary>
    public IDeviceHandle? Handle { get; } = handle;

    /// <summary>
    /// The game device behind <see cref="Handle"/>.
    /// </summary>
    public PoweredDevice? Device => Handle?.Device;
}

/// <summary>
/// A value a rule reads.
/// </summary>
public abstract class Signal
{
    /// <summary>
    /// "modid.name". Saved in rules, so never rename it.
    /// </summary>
    public abstract string Id { get; }

    /// <summary>
    /// Describes the value.
    /// </summary>
    public abstract ParamSpec Value { get; }

    /// <summary>
    /// Whether the value differs from device to device. A rule with such a signal in its conditions is
    /// evaluated separately for each of its target devices.
    /// </summary>
    public virtual bool PerDevice => false;

    /// <summary>
    /// Reads the value. Returns false when there is none, which makes the condition not hold.
    /// </summary>
    public abstract bool TryRead(in RuleContext context, out double value);
}

/// <summary>
/// A value a rule holds on a device, such as power on or off.
/// </summary>
public abstract class Setting
{
    /// <summary>
    /// "modid.name". Saved in rules, so never rename it.
    /// </summary>
    public abstract string Id { get; }

    /// <summary>
    /// Describes the value.
    /// </summary>
    public abstract ParamSpec Value { get; }

    /// <summary>
    /// Whether the device in <paramref name="context"/> has this setting.
    /// </summary>
    public abstract bool AppliesTo(in RuleContext context);

    /// <summary>
    /// The device's current value.
    /// </summary>
    public abstract double Read(in RuleContext context);

    /// <summary>
    /// The value the device had before automation changed it, when the game state records one. The engine asks
    /// as a hold begins and restores this value on release instead of the current one, so that a hold survives
    /// loading a save.
    /// </summary>
    public virtual bool TryReadBeforeHold(in RuleContext context, out double value)
    {
        value = 0;
        return false;
    }

    /// <summary>
    /// Whether <paramref name="value"/> can be written now. When false the engine writes nothing and asks again
    /// on a later tick, which lets a setting spread its changes out.
    /// </summary>
    public virtual bool CanWrite(in RuleContext context, double value) => true;

    /// <summary>
    /// Gives the device this value. The engine calls this on every tick while a rule holds the value, so that a
    /// change made by anything else is put back. Writing a value the device already has must do no harm.
    /// </summary>
    public abstract void Write(in RuleContext context, double value);
}

/// <summary>
/// An action fired once, such as surfacing or raising an alert.
/// </summary>
public abstract class Command
{
    /// <summary>
    /// "modid.name". Saved in rules, so never rename it.
    /// </summary>
    public abstract string Id { get; }

    /// <summary>
    /// Describes each argument, in order.
    /// </summary>
    public virtual IReadOnlyList<ParamSpec> Parameters => [];

    /// <summary>
    /// Does the action. <paramref name="args"/> are the values saved in the rule.
    /// </summary>
    public abstract void Run(in RuleContext context, IReadOnlyList<double> args);
}

/// <summary>
/// Optionally implemented by a modded device to describe itself to automation.
/// </summary>
public interface IAutomatable
{
    /// <summary>
    /// Whether the device has nothing to do.
    /// </summary>
    bool IsIdle { get; }

    /// <summary>
    /// Whether automation may act on the device.
    /// </summary>
    bool CanAutomate { get; }

    /// <summary>
    /// What the device draws in standby, in kW, or null to use the figure for its def, see
    /// <see cref="AutomationRegistry.GetStandbyPower"/>. While <see cref="IsIdle"/> and <see cref="CanAutomate"/>, the
    /// device stays on and draws this in place of its base draw.
    /// </summary>
    float? StandbyPower => null;
}
