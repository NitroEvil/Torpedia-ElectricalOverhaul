using Torpedia;

namespace TorpediaElectricalOverhaul.Tests;

public sealed class StandbyTests
{
    private sealed class Lamp(float? standby) : IAutomatable
    {
        public bool IsIdle => true;

        public bool CanAutomate => true;

        public float? StandbyPower => standby;
    }

    private sealed class Plain : IAutomatable
    {
        public bool IsIdle => true;

        public bool CanAutomate => true;
    }

    [Test]
    [Arguments(typeof(ManufacturingDevice))]
    [Arguments(typeof(Stove))]
    [Arguments(typeof(OxygenStation))]
    [Arguments(typeof(FirstAidStation))]
    [Arguments(typeof(Helm))]
    [Arguments(typeof(DefenceTurret))]
    [Arguments(typeof(TorpedoTube))]
    public async Task A_crewed_device_is_idle_without_an_operator_in_place(Type type)
    {
        await Assert.That(Standby.IsIdle(type, new DeviceUse())).IsTrue();
        await Assert.That(Standby.IsIdle(type, new DeviceUse(Busy: true))).IsFalse();
    }

    [Test]
    public async Task An_engine_is_idle_at_zero_throttle()
    {
        await Assert.That(Standby.IsIdle(typeof(Propulsion), new DeviceUse(Busy: true))).IsTrue();
        await Assert.That(Standby.IsIdle(typeof(Propulsion), new DeviceUse(Throttle: true))).IsFalse();
    }

    [Test]
    public async Task A_diving_plane_is_idle_while_the_helm_is_unmanned()
    {
        await Assert.That(Standby.IsIdle(typeof(DivingPlane), new DeviceUse())).IsTrue();
        await Assert.That(Standby.IsIdle(typeof(DivingPlane), new DeviceUse(HelmManned: true))).IsFalse();
    }

    [Test]
    public async Task A_ballast_tank_is_idle_at_its_target_and_unused()
    {
        await Assert.That(Standby.IsIdle(typeof(BuoyancyTank), new DeviceUse())).IsTrue();
        await Assert.That(Standby.IsIdle(typeof(BuoyancyTank), new DeviceUse(Pumping: true))).IsFalse();
        await Assert.That(Standby.IsIdle(typeof(BuoyancyTank), new DeviceUse(Busy: true))).IsFalse();
    }

    [Test]
    public async Task A_sprinkler_pump_is_idle_without_a_fire_and_a_drain_pump_never_is()
    {
        await Assert.That(Standby.IsIdle(typeof(WaterPump), new DeviceUse(SprinklerPump: true))).IsTrue();
        await Assert.That(Standby.IsIdle(typeof(WaterPump), new DeviceUse(SprinklerPump: true, Fire: true))).IsFalse();
        await Assert.That(Standby.IsIdle(typeof(WaterPump), new DeviceUse())).IsFalse();
    }

    [Test]
    [Arguments(typeof(ManualHelm))]
    [Arguments(typeof(Refrigerator))]
    [Arguments(typeof(Sonar))]
    [Arguments(typeof(Radar))]
    [Arguments(typeof(WaterPump))]
    [Arguments(typeof(Light))]
    [Arguments(typeof(Sail))]
    public async Task Anything_not_listed_is_never_idle(Type type)
    {
        await Assert.That(Standby.IsIdle(type, new DeviceUse())).IsFalse();
    }

    [Test]
    public async Task The_standby_level_is_the_default_unless_the_def_or_the_device_declares_one()
    {
        await Assert.That(Standby.Level("test.plain", null)).IsEqualTo(0.1f);
        await Assert.That(Standby.Level("test.plain", new Plain())).IsEqualTo(0.1f);

        AutomationRegistry.SetStandbyPower("test.lit", 0.5f);
        await Assert.That(Standby.Level("test.lit", null)).IsEqualTo(0.5f);
        await Assert.That(Standby.Level("test.lit", new Lamp(null))).IsEqualTo(0.5f);
        await Assert.That(Standby.Level("test.lit", new Lamp(2f))).IsEqualTo(2f);
        await Assert.That(Standby.Level("test.lit", new Lamp(-1f))).IsEqualTo(0f);
        await Assert.That(() => AutomationRegistry.SetStandbyPower("test.lit", -1f)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Standby_takes_the_draw_down_to_the_level_and_use_brings_it_back()
    {
        var offset = Standby.FromUse(0f, 5f, 0.5f, standby: true);
        await Assert.That(5f + offset).IsEqualTo(0.5f);
        // Applied again over itself.
        await Assert.That(Standby.FromUse(offset, 5f, 0.5f, standby: true)).IsEqualTo(offset);
        await Assert.That(Standby.FromUse(offset, 5f, 0.5f, standby: false)).IsEqualTo(0f);
        // The game has written a draw for use.
        await Assert.That(Standby.FromUse(10f, 5f, 0.5f, standby: true)).IsEqualTo(10f);
    }

    [Test]
    [Arguments(0.1f, 0.1f)]
    [Arguments(0.05f, 0.1f)]
    [Arguments(0f, 0.1f)]
    public async Task A_device_already_at_or_below_its_level_is_left_alone(float baseDraw, float level)
    {
        await Assert.That(Standby.FromUse(0f, baseDraw, level, standby: true)).IsEqualTo(0f);
    }
}
