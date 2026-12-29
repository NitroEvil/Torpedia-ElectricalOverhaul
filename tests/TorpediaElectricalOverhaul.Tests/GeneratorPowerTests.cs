namespace TorpediaElectricalOverhaul.Tests;

public sealed class GeneratorPowerTests
{
    private static readonly GeneratorOutput _reactor = new(250, true);

    private static BatteryCharge Battery(double ratio, long id = 2, bool supplying = true) => new(id, ratio * 100, 100, supplying);

    private static float Share(double charge, float pooled = 0, bool docked = false, params GeneratorOutput[] generators) =>
        GeneratorPower.Share(docked, [Battery(charge)], pooled, generators.Length > 0 ? generators : [_reactor]);

    [Test]
    [Arguments(1.0, 0f, 0f)]
    [Arguments(0.9, 0f, 0.02f)]
    [Arguments(0.9, 4f, 0.012f)]
    [Arguments(0.9, 10f, 0f)]
    [Arguments(0.9, 25f, 0f)]
    [Arguments(0.0, 0f, 0.2f)]
    public async Task Output_is_what_the_batteries_lack(double charge, float pooled, float share)
    {
        // A battery of 100 and a generator that gives 500 in a game tick.
        await Assert.That(Share(charge, pooled)).IsEqualTo(share).Within(0.0001f);
    }

    [Test]
    public async Task A_need_over_the_capacity_gives_full_output()
    {
        await Assert.That(Share(0, generators: new GeneratorOutput(25, true))).IsEqualTo(1f);
    }

    [Test]
    public async Task Generators_share_in_proportion_to_capacity()
    {
        // 100 lacking over 2 x (50 + 150): each runs at a quarter, so the larger gives three times as much.
        await Assert.That(Share(0, generators: [new(50, true), new(150, true)])).IsEqualTo(0.25f);
    }

    [Test]
    public async Task A_generator_that_cannot_run_is_left_out_of_the_capacity()
    {
        await Assert.That(Share(0, generators: [_reactor, new(250, false)])).IsEqualTo(0.2f);
    }

    [Test]
    public async Task A_network_no_battery_supplies_gets_full_output()
    {
        await Assert.That(GeneratorPower.Share(false, [], 0, [_reactor])).IsEqualTo(1f);
        await Assert.That(GeneratorPower.Share(false, [Battery(1, supplying: false)], 0, [_reactor])).IsEqualTo(1f);
    }

    [Test]
    public async Task A_battery_that_is_off_still_counts_beside_a_supplying_one()
    {
        await Assert.That(GeneratorPower.Share(false, [Battery(1), Battery(0.9, 3, supplying: false)], 0, [_reactor]))
            .IsEqualTo(0.02f).Within(0.0001f);
    }

    [Test]
    public async Task A_docked_vessel_burns_nothing()
    {
        await Assert.That(Share(0, docked: true)).IsEqualTo(0f);
        await Assert.That(GeneratorPower.Share(true, [], 0, [_reactor])).IsEqualTo(0f);
    }

    [Test]
    public async Task Fuel_time_covers_both_power_ticks_of_a_game_tick()
    {
        await Assert.That(GeneratorPower.FuelTime(1200, 1)).IsEqualTo(600f);
        await Assert.That(GeneratorPower.FuelTime(1200, 0.25f)).IsEqualTo(2400f);
        await Assert.That(GeneratorPower.FuelTime(1200, 0)).IsNull();
        await Assert.That(GeneratorPower.FuelTime(1200, 0.0005f)).IsNull();
        await Assert.That(GeneratorPower.FuelTime(0, 0)).IsEqualTo(0f);
    }

    [Test]
    [Arguments(1f, 0.0294f)]
    [Arguments(0.0294f, 1f)]
    [Arguments(0.0294f, 0f)]
    [Arguments(0f, 0.0294f)]
    public async Task The_average_follows_a_jump_at_once(float average, float share)
    {
        await Assert.That(GeneratorPower.Average(average, share)).IsEqualTo(share);
    }

    [Test]
    public async Task The_average_evens_out_a_burst()
    {
        // The Automation Server draws 5 kW more in a burst: 14.7 to 19.7 of 500 kW.
        await Assert.That(GeneratorPower.Average(0.0294f, 0.0394f)).IsEqualTo(0.0296f).Within(0.00001f);
    }

    [Test]
    public async Task An_uncontrolled_generator_is_read_from_its_last_power_tick()
    {
        // The game's own quarter output on a full network.
        var share = GeneratorPower.ShareOf(62.5f, 250);
        await Assert.That(share).IsEqualTo(0.25f);
        await Assert.That(GeneratorPower.FuelTime(1200, share)).IsEqualTo(2400f);
        await Assert.That(GeneratorPower.ShareOf(0, 0)).IsEqualTo(0f);
    }
}
