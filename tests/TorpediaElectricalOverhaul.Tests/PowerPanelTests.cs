using Torpedia.Ui;

namespace TorpediaElectricalOverhaul.Tests;

public sealed class PowerPanelTests
{
    [Test]
    [Arguments(9.8f, 500f, false, "9.8 of 500 kW", ValueTone.Positive)]
    [Arguments(424f, 500f, false, "424.0 of 500 kW", ValueTone.Positive)]
    [Arguments(425f, 500f, false, "425.0 of 500 kW", ValueTone.Warning)]
    [Arguments(560f, 500f, false, "560.0 of 500 kW", ValueTone.Bad)]
    [Arguments(9.8f, 0f, false, "9.8 kW, nothing generating", ValueTone.Bad)]
    [Arguments(0f, 0f, false, "0.0 kW, nothing generating", ValueTone.Neutral)]
    [Arguments(9.8f, 0f, true, "9.8 kW", ValueTone.Neutral)]
    [Arguments(9.8f, 500f, true, "9.8 of 500 kW", ValueTone.Neutral)]
    public async Task Use_is_out_of_what_can_be_made(float draw, float capacity, bool docked, string text, ValueTone tone)
    {
        await Assert.That(PowerPanel.Use(draw, capacity, docked)).IsEqualTo((text, tone));
    }

    [Test]
    [Arguments(1f, 0f, false, "Full", ValueTone.Positive)]
    [Arguments(1f, 115f, false, "Full", ValueTone.Positive)]
    [Arguments(0.64f, 125f, false, "Charging +125 kW, 64%", ValueTone.Positive)]
    [Arguments(0.64f, 0.05f, false, "Steady, 64%", ValueTone.Neutral)]
    [Arguments(0.48f, -9.8f, false, "Draining 9.8 kW, 48%", ValueTone.Bad)]
    [Arguments(0f, -9.8f, false, "Empty", ValueTone.Bad)]
    [Arguments(0.3f, 0f, true, "Shore power", ValueTone.Positive)]
    [Arguments(null, 0f, false, "None", ValueTone.Neutral)]
    public async Task Batteries_say_what_they_are_doing(float? ratio, float surplus, bool docked, string text, ValueTone tone)
    {
        await Assert.That(PowerPanel.Batteries(ratio, surplus, docked)).IsEqualTo((text, tone));
    }

    [Test]
    [Arguments(null, true, "Unlimited", ValueTone.Neutral)]
    [Arguments(null, false, "Not in use", ValueTone.Neutral)]
    [Arguments(0.0, false, "None", ValueTone.Bad)]
    [Arguments(5.25, true, "5.3 hours", ValueTone.Neutral)]
    [Arguments(87.0, true, "3.6 days", ValueTone.Neutral)]
    public async Task Fuel_left_reads_in_hours_or_days(double? hours, bool generating, string text, ValueTone tone)
    {
        await Assert.That(PowerPanel.Fuel(hours, generating)).IsEqualTo((text, tone));
    }

    [Test]
    public async Task A_supply_within_the_noise_counts_as_the_draw()
    {
        await Assert.That(VesselPower.WithoutNoise(9.9f, 9.8f)).IsEqualTo(9.8f);
        await Assert.That(VesselPower.WithoutNoise(10.1f, 9.8f)).IsEqualTo(10.1f);
    }
}
