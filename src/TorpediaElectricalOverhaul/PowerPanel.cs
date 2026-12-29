using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Torpedia;
using Torpedia.Ui;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// Replaces the power draw and supplied power rows of the vessel information with the power used out of what the
/// generators can make, what the batteries are doing, and how long the fuel lasts.
/// </summary>
[HarmonyPatch]
internal static class PowerPanel
{
    // The share of the capacity from which the use is shown as near the limit.
    private const float _nearLimit = 0.85f;

    // Smoothing leaves a little of a flow behind for a while after it ends.
    private const float _flowing = 0.1f;

    // Read mid-tick, a full battery sits just under full.
    private const float _full = 0.999f;

    private static readonly GameString _use = GameString.GetOrCreate("ElectricalOverhaul.PowerUse", "Power Use");

    private static readonly GameString _batteries = GameString.GetOrCreate("ElectricalOverhaul.Batteries", "Batteries");

    private static readonly GameString _fuel = GameString.GetOrCreate("ElectricalOverhaul.FuelLeft", "Fuel Left");

    private static MethodBase TargetMethod() => AccessTools.Method(AccessTools.Inner(typeof(VesselUi), "Window"), "DrawData");

    /// <summary>
    /// The power used out of <paramref name="capacity"/>, which is 0 when no generator can run.
    /// </summary>
    public static (string Text, ValueTone Tone) Use(float draw, float capacity, bool docked)
    {
        var used = draw.ToString("0.0", CultureInfo.InvariantCulture);
        var tone = docked ? ValueTone.Neutral
            : draw > capacity ? ValueTone.Bad
            : draw >= _nearLimit * capacity ? ValueTone.Warning
            : ValueTone.Positive;
        return capacity > 0f ? (string.Create(CultureInfo.InvariantCulture, $"{used} of {capacity:0} kW"), tone)
            : docked ? ($"{used} kW", tone)
            : ($"{used} kW, nothing generating", draw > 0f ? ValueTone.Bad : ValueTone.Neutral);
    }

    /// <summary>
    /// What the batteries are doing.
    /// </summary>
    /// <param name="ratio">How full they are together, or null when there are none.</param>
    /// <param name="surplus">What is generated beyond the use. Negative is taken from them.</param>
    /// <param name="docked">Whether the vessel is docked, where they fill for free.</param>
    public static (string Text, ValueTone Tone) Batteries(float? ratio, float surplus, bool docked)
    {
        if (ratio is not { } charge)
        {
            return ("None", ValueTone.Neutral);
        }

        var percent = $"{(int)MathF.Round(charge * 100f)}%";
        var flow = MathF.Abs(surplus);
        var power = flow.ToString(flow < 10f ? "0.0" : "0", CultureInfo.InvariantCulture);
        return docked ? ("Shore power", ValueTone.Positive)
            : surplus < -_flowing ? charge <= 0f ? ("Empty", ValueTone.Bad) : ($"Draining {power} kW, {percent}", ValueTone.Bad)
            : charge >= _full ? ("Full", ValueTone.Positive)
            : surplus > _flowing ? ($"Charging +{power} kW, {percent}", ValueTone.Positive)
            : ($"Steady, {percent}", ValueTone.Neutral);
    }

    /// <summary>
    /// How long the generators' fuel lasts at the current use.
    /// </summary>
    /// <param name="hours">The game hours it lasts, or null when none is burned.</param>
    /// <param name="generating">Whether a generator is on and able to run.</param>
    public static (string Text, ValueTone Tone) Fuel(double? hours, bool generating) => hours switch
    {
        null => (generating ? "Unlimited" : "Not in use", ValueTone.Neutral),
        <= 0 => ("None", ValueTone.Bad),
        >= 24 => (string.Create(CultureInfo.InvariantCulture, $"{hours / 24:0.0} days"), ValueTone.Neutral),
        _ => (string.Create(CultureInfo.InvariantCulture, $"{hours:0.0} hours"), ValueTone.Neutral),
    };

    private static void Draw(Submarine submarine, in ValueBlock block)
    {
        var capacity = VesselPower.Capacity(submarine);
        var docked = GameManager.IsDocked;
        submarine.BatteryTotals(out var charge, out var most);
        float? ratio = most > 0f ? charge / most : null;

        var use = Use(VesselPower.Draw, capacity, docked);
        ValueWidgets.Row(_use.DisplayString, use.Text, in block, evaluation: ValueWidgets.Tone(use.Tone), fill: true);
        var batteries = Batteries(ratio, VesselPower.Surplus, docked);
        ValueWidgets.Row(_batteries.DisplayString, batteries.Text, in block, evaluation: ValueWidgets.Tone(batteries.Tone), fill: true);
        if (submarine.Devices.OfType<SolidFuelEngine>().Any())
        {
            var fuel = Fuel(GeneratorPower.FuelHours(submarine), capacity > 0f);
            ValueWidgets.Row(_fuel.DisplayString, fuel.Text, in block, evaluation: ValueWidgets.Tone(fuel.Tone), fill: true);
        }
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var from = code.FindIndex(instruction => instruction.LoadsField(AccessTools.Field(typeof(GameStrings), nameof(GameStrings.PowerDrawString))));
        var supplied = code.FindIndex(instruction => instruction.Calls(AccessTools.PropertyGetter(typeof(GridBase), nameof(GridBase.TotalPowerProduction))));
        var to = supplied < 0 ? -1 : code.FindIndex(supplied, instruction => instruction.operand is MethodInfo { Name: "DrawDataRow" });
        // The last arguments of the row are the block, by reference, and the kind.
        if (from < 0 || to < from || (code[to - 2].opcode != OpCodes.Ldloca_S && code[to - 2].opcode != OpCodes.Ldloca))
        {
            PowerControl.Log("The vessel information is not as expected and keeps the game's power rows.");
            return code;
        }

        CodeInstruction[] draw =
        [
            new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(code[from]),
            new CodeInstruction(code[to - 2].opcode, code[to - 2].operand),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(PowerPanel), nameof(Draw))),
        ];
        code.RemoveRange(from, to - from + 1);
        code.InsertRange(from, draw);
        return code;
    }
}
