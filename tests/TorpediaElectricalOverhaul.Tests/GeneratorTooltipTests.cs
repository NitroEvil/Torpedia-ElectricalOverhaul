using HarmonyLib;
using Torpedia;

namespace TorpediaElectricalOverhaul.Tests;

public sealed class GeneratorTooltipTests
{
    // Against the game's own tooltip method, so that a change to it shows here.
    [Test]
    public async Task The_tooltip_and_power_patches_apply_to_the_game()
    {
        var log = PowerControl.Log;
        var warnings = new List<string>();
        PowerControl.Log = warnings.Add;
        var harmony = new Harmony(nameof(GeneratorTooltipTests));
        try
        {
            var tooltip = harmony.CreateClassProcessor(typeof(GeneratorTooltip)).Patch();
            var power = harmony.CreateClassProcessor(typeof(Throttle)).Patch();
            var supplied = harmony.CreateClassProcessor(typeof(VesselPower)).Patch();

            var panel = harmony.CreateClassProcessor(typeof(PowerPanel)).Patch();

            await Assert.That(tooltip.Count + power.Count + supplied.Count + panel.Count).IsEqualTo(4);
            await Assert.That(warnings).IsEmpty();
            var calls = PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(SolidFuelEngine), nameof(SolidFuelEngine.DrawTooltip)));
            await Assert.That(calls.Count(c => c.Calls(AccessTools.Method(typeof(GeneratorTooltip), "FuelTime")))).IsEqualTo(1);
            var rows = PatchProcessor.GetCurrentInstructions(AccessTools.Method(AccessTools.Inner(typeof(Torpedia.Ui.VesselUi), "Window"), "DrawData"));
            await Assert.That(rows.Count(c => c.Calls(AccessTools.Method(typeof(PowerPanel), "Draw")))).IsEqualTo(1);
            await Assert.That(rows.Count(c => c.Calls(AccessTools.PropertyGetter(typeof(GridBase), nameof(GridBase.TotalPowerProduction))))).IsEqualTo(0);
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            PowerControl.Log = log;
        }
    }
}
