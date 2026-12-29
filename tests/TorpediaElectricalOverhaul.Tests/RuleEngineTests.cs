using System.Xml.Linq;

namespace TorpediaElectricalOverhaul.Tests;

public sealed class RuleEngineTests
{
    private readonly FakeSignal _signal = new();
    private readonly FakePower _power = new();
    private readonly FakeDevice _device = new();
    private readonly List<string> _log = [];
    private readonly RuleEngine _engine;

    public RuleEngineTests()
    {
        AutomationRegistry.Register(_signal);
        AutomationRegistry.Register(_power);
        _engine = new RuleEngine(_log.Add);
    }

    // Active while the signal is above 10, holding power at the given value.
    private Rule Above(double power, string id = "rule") => new()
    {
        Id = id,
        When = [new Condition(_signal.Id, Compare.Greater, 10)],
        Holds = [new Hold(_power.Id, power)],
    };

    private void Tick(double signal, params Rule[] rules)
    {
        _signal.Current = signal;
        _engine.Tick(new RuleSet { Rules = rules }, null, _ => [_device]);
    }

    [Test]
    public async Task Latch_stays_active_between_the_When_and_Until_thresholds()
    {
        var rule = Above(0) with { Until = [new Condition(_signal.Id, Compare.Less, 5)] };
        Tick(11, rule);
        Tick(7, rule);
        await Assert.That(_device.Power).IsEqualTo(0);
        Tick(4, rule);
        await Assert.That(_device.Power).IsEqualTo(1);
        Tick(7, rule);
        await Assert.That(_device.Power).IsEqualTo(1);
    }

    [Test]
    public async Task The_higher_rule_wins_and_the_lower_one_takes_over_after_it()
    {
        var top = Above(1, "top");
        var bottom = Above(0, "bottom") with { When = [new Condition(_signal.Id, Compare.Greater, 0)] };
        Tick(11, top, bottom);
        await Assert.That(_device.Power).IsEqualTo(1);
        Tick(5, top, bottom);
        await Assert.That(_device.Power).IsEqualTo(0);
        Tick(0, top, bottom);
        await Assert.That(_device.Power).IsEqualTo(1);
    }

    [Test]
    public async Task A_write_the_setting_defers_is_made_on_a_later_tick()
    {
        var rule = Above(0);
        _device.Busy = true;
        Tick(11, rule);
        await Assert.That(_device.Writes).IsEqualTo(0);
        _device.Busy = false;
        Tick(11, rule);
        await Assert.That(_device.Power).IsEqualTo(0);
        _device.Busy = true;
        Tick(0, rule);
        await Assert.That(_device.Power).IsEqualTo(0);
        _device.Busy = false;
        Tick(0, rule);
        await Assert.That(_device.Power).IsEqualTo(1);
    }

    [Test]
    public async Task A_per_device_signal_latches_each_device_on_its_own()
    {
        _signal.EachDevice = true;
        _device.Signal = 11;
        FakeDevice other = new();
        _engine.Tick(new RuleSet { Rules = [Above(0)] }, null, _ => [_device, other]);
        await Assert.That(_device.Power).IsEqualTo(0);
        await Assert.That(other.Power).IsEqualTo(1);
    }

    [Test]
    public async Task Release_leaves_a_device_the_player_had_off_off()
    {
        _device.Power = 0;
        Tick(11, Above(1));
        await Assert.That(_device.Power).IsEqualTo(1);
        Tick(0, Above(1));
        await Assert.That(_device.Power).IsEqualTo(0);
    }

    [Test]
    public async Task A_new_engine_releases_to_the_value_the_device_records_from_before_the_hold()
    {
        // As after loading a save: the device is still off, and records that it was on.
        _device.Power = 0;
        _device.RecordedBefore = 1;
        Tick(11, Above(0));
        Tick(0, Above(0));
        await Assert.That(_device.Power).IsEqualTo(1);
    }

    [Test]
    public async Task Tick_reports_whether_it_changed_anything()
    {
        _signal.Current = 11;
        var rules = new RuleSet { Rules = [Above(0)] };
        await Assert.That(_engine.Tick(rules, null, _ => [_device])).IsTrue();
        await Assert.That(_engine.Tick(rules, null, _ => [_device])).IsFalse();
    }

    [Test]
    public async Task A_held_value_changed_by_something_else_is_written_again()
    {
        Tick(11, Above(0));
        _device.Power = 1;
        Tick(12, Above(0));
        await Assert.That(_device.Power).IsEqualTo(0);
        Tick(0, Above(0));
        await Assert.That(_device.Power).IsEqualTo(1);
    }

    [Test]
    public async Task ForSeconds_needs_the_condition_to_hold_without_a_break()
    {
        var rule = Above(0) with { ForSeconds = 2 };
        Tick(11, rule);
        Tick(11, rule);
        Tick(0, rule);
        Tick(11, rule);
        Tick(11, rule);
        await Assert.That(_device.Power).IsEqualTo(1);
        Tick(11, rule);
        await Assert.That(_device.Power).IsEqualTo(0);
    }

    [Test]
    public async Task A_rule_with_an_unknown_id_is_skipped_and_kept_on_save()
    {
        var rule = Above(0) with { OnEnter = [new CommandCall("gone.command", [])] };
        Tick(11, rule);
        await Assert.That(_engine.BrokenRuleIds).Contains("rule");
        await Assert.That(_device.Writes).IsEqualTo(0);
        var saved = new RuleSet { Rules = [rule] }.Serialize();
        await Assert.That(RuleSet.TryParse(saved, out var loaded)).IsTrue();
        await Assert.That(loaded!.Rules[0].OnEnter[0].Command).IsEqualTo("gone.command");
        await Assert.That(XNode.DeepEquals(loaded.Serialize(), saved)).IsTrue();
    }

    [Test]
    public async Task A_newer_version_is_not_parsed_and_does_not_run()
    {
        var newer = new RuleSet { Version = RuleSet.CurrentVersion + 1, Rules = [Above(0)] };
        await Assert.That(RuleSet.TryParse(newer.Serialize(), out _)).IsFalse();
        _signal.Current = 11;
        _engine.Tick(newer, null, _ => [_device]);
        await Assert.That(_device.Writes).IsEqualTo(0);
    }

    [Test]
    public async Task A_throwing_signal_disables_only_its_rule_and_logs_once()
    {
        var bad = new FakeSignal { Throws = true };
        AutomationRegistry.Register(bad);
        var broken = Above(1, "bad") with { When = [new Condition(bad.Id, Compare.Greater, 0)] };
        Tick(11, broken, Above(0));
        Tick(11, broken, Above(0));
        await Assert.That(_engine.FailedRuleIds).IsEquivalentTo(["bad"]);
        await Assert.That(_log.Count).IsEqualTo(1);
        await Assert.That(_device.Power).IsEqualTo(0);
    }

    [Test]
    public async Task Rules_survive_an_XML_round_trip()
    {
        var rules = new RuleSet
        {
            Rules =
            [
                Above(0) with
                {
                    Name = "Name",
                    Enabled = false,
                    Preset = "test.preset",
                    Target = "lights",
                    MatchAny = true,
                    Until = [new Condition(_signal.Id, Compare.LessOrEqual, 2.5)],
                    ForSeconds = 3,
                    OnEnter = [new CommandCall("test.command", [1, 2])],
                    OnExit = [new CommandCall("test.command", [])],
                },
            ],
        };
        var xml = rules.Serialize();
        await Assert.That(xml.Name.LocalName).IsEqualTo("Rules");
        await Assert.That(RuleSet.TryParse(XElement.Parse(xml.ToString()), out var loaded)).IsTrue();
        await Assert.That(XNode.DeepEquals(loaded!.Serialize(), xml)).IsTrue();
        await Assert.That(xml.ToString()).Contains("Compare=\"LessOrEqual\"");
    }

    [Test]
    [Arguments("<Other Version=\"1\" />")]
    [Arguments("<Rules />")]
    [Arguments("<Rules Version=\"one\" />")]
    [Arguments("<Rules Version=\"1\"><Rule Enabled=\"yes\" /></Rules>")]
    [Arguments("<Rules Version=\"1\"><Rule ForSeconds=\"99999999999\" /></Rules>")]
    [Arguments("<Rules Version=\"1\"><Rule><When Compare=\"Equal\" Value=\"1\" /></Rule></Rules>")]
    [Arguments("<Rules Version=\"1\"><Rule><When Signal=\"a\" Compare=\"9\" Value=\"1\" /></Rule></Rules>")]
    [Arguments("<Rules Version=\"1\"><Rule><Hold Setting=\"a\" /></Rule></Rules>")]
    public async Task Malformed_data_is_not_parsed(string xml)
    {
        await Assert.That(RuleSet.TryParse(XElement.Parse(xml), out _)).IsFalse();
    }
}
