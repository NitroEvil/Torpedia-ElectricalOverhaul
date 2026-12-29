using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Torpedia;
using Torpedia.Ui;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// Makes a generator's tooltip show the power delivered in a game tick, and the fuel time at the rate fuel is burned.
/// The game's own figures are for one of its two power ticks.
/// </summary>
[HarmonyPatch(typeof(SolidFuelEngine), nameof(SolidFuelEngine.DrawTooltip))]
internal static class GeneratorTooltip
{
    /// <summary>
    /// The fuel time the tooltip shows for <paramref name="ticks"/> fuel ticks.
    /// </summary>
    internal static ReadOnlySpan<char> FuelTime(Span<char> buffer, float ticks, SolidFuelEngine engine) =>
        GeneratorPower.FuelTime(ticks, Throttle.BurnShare(engine)) is { } shown
            ? ValueWidgets.GameDuration(buffer, shown)
            : "Unlimited";

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var power = AccessTools.Field(typeof(SolidFuelEngine), "_currentPowerValue");
        MethodInfo duration = AccessTools.Method(typeof(ValueWidgets), nameof(ValueWidgets.GameDuration));
        var powerAt = code.FindIndex(instruction => instruction.LoadsField(power));
        var durationAt = code.FindIndex(instruction => instruction.Calls(duration));
        if (powerAt < 0 || durationAt < 0)
        {
            PowerControl.Log("The generator tooltip is not as expected and is left as the game draws it.");
            return code;
        }

        // The buffer and the ticks are on the stack already.
        var call = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[durationAt]);
        code[durationAt].opcode = OpCodes.Call;
        code[durationAt].operand = AccessTools.Method(typeof(GeneratorTooltip), nameof(FuelTime));
        code.Insert(durationAt, call);

        // Both edits are placed by their own index, and the later one is made first.
        code.InsertRange(powerAt + 1,
        [
            new CodeInstruction(OpCodes.Ldc_R4, (float)GeneratorPower.PowerTicksPerGameTick),
            new CodeInstruction(OpCodes.Mul),
        ]);
        return code;
    }
}
