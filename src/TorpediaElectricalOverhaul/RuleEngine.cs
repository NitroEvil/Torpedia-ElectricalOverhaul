using Torpedia;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// Runs a vessel's rules. Use one engine per vessel and call <see cref="Tick"/> once per game second.
/// </summary>
/// <param name="log">Receives one line when a rule is disabled because a signal, setting or command threw.</param>
public sealed class RuleEngine(Action<string> log)
{
    private readonly HashSet<string> _broken = [];
    private readonly HashSet<string> _failed = [];
    private readonly Dictionary<(string Setting, IDeviceHandle Device), Held> _held = [];
    private Dictionary<(string Rule, IDeviceHandle? Device), Latch> _latches = [];
    private bool _changed;

    /// <summary>
    /// Ids of rules skipped on the last tick because they refer to something not registered.
    /// </summary>
    public IReadOnlySet<string> BrokenRuleIds => _broken;

    /// <summary>
    /// Ids of rules disabled for the life of this engine because something they use threw.
    /// </summary>
    public IReadOnlySet<string> FailedRuleIds => _failed;

    /// <summary>
    /// Evaluates every rule, fires commands and applies held settings.
    /// </summary>
    /// <param name="rules">The rules, highest priority first. A newer version than this library's does not run.</param>
    /// <param name="grid">The vessel, passed on to signals, settings and commands.</param>
    /// <param name="devices">The devices a rule's <see cref="Rule.Target"/> names.</param>
    /// <returns>Whether a write changed what a setting reads, or a command ran.</returns>
    public bool Tick(RuleSet rules, GridBase? grid, Func<string, IEnumerable<IDeviceHandle>> devices)
    {
        if (rules.Version > RuleSet.CurrentVersion)
        {
            return false;
        }

        _changed = false;
        _broken.Clear();
        var latches = new Dictionary<(string, IDeviceHandle?), Latch>();
        var wanted = new Dictionary<(string Setting, IDeviceHandle Device), (double Value, string Rule)>();

        foreach (var rule in rules.Rules)
        {
            if (!rule.Enabled || _failed.Contains(rule.Id))
            {
                continue;
            }

            if (IsBroken(rule))
            {
                _broken.Add(rule.Id);
                continue;
            }

            try
            {
                Evaluate(rule, grid, devices, latches, wanted);
            }
            catch (Exception exception)
            {
                Fail(rule.Id, exception);
            }
        }

        _latches = latches;
        Apply(grid, wanted);
        return _changed;
    }

    private static bool IsBroken(Rule rule) =>
        rule.When.Concat(rule.Until).Any(c => AutomationRegistry.FindSignal(c.Signal) is null)
        || rule.Holds.Any(h => AutomationRegistry.FindSetting(h.Setting) is null)
        || rule.OnEnter.Concat(rule.OnExit).Any(c => AutomationRegistry.FindCommand(c.Command) is null);

    private void Evaluate(
        Rule rule,
        GridBase? grid,
        Func<string, IEnumerable<IDeviceHandle>> devices,
        Dictionary<(string, IDeviceHandle?), Latch> latches,
        Dictionary<(string Setting, IDeviceHandle Device), (double Value, string Rule)> wanted)
    {
        var targets = devices(rule.Target).ToList();
        var perDevice = rule.When.Concat(rule.Until).Any(c => AutomationRegistry.FindSignal(c.Signal)!.PerDevice);
        List<IDeviceHandle?> subjects = perDevice ? [.. targets] : [null];
        foreach (var subject in subjects)
        {
            var context = new RuleContext(grid, subject);
            var latch = _latches.GetValueOrDefault((rule.Id, subject));
            var when = Holds(rule.When, rule.MatchAny, context);
            var until = rule.Until.Count == 0 ? !when : Holds(rule.Until, rule.MatchAny, context);
            IReadOnlyList<CommandCall> calls = [];
            if (latch.Active)
            {
                if (until)
                {
                    latch = default;
                    calls = rule.OnExit;
                }
            }
            else if (when && !until)
            {
                latch.Seconds++;
                if (latch.Seconds > rule.ForSeconds)
                {
                    latch.Active = true;
                    calls = rule.OnEnter;
                }
            }
            else
            {
                latch = default;
            }

            latches[(rule.Id, subject)] = latch;
            foreach (var call in calls)
            {
                AutomationRegistry.FindCommand(call.Command)!.Run(context, call.Args);
                _changed = true;
            }

            if (!latch.Active)
            {
                continue;
            }

            foreach (var device in subject is null ? targets : [subject])
            {
                foreach (var hold in rule.Holds)
                {
                    if (AutomationRegistry.FindSetting(hold.Setting)!.AppliesTo(new RuleContext(grid, device)))
                    {
                        wanted.TryAdd((hold.Setting, device), (hold.Value, rule.Id));
                    }
                }
            }
        }
    }

    private static bool Holds(IReadOnlyList<Condition> conditions, bool any, RuleContext context)
    {
        bool Test(Condition condition) =>
            AutomationRegistry.FindSignal(condition.Signal)!.TryRead(context, out var value)
            && condition.Compare switch
            {
                Compare.Equal => value == condition.Value,
                Compare.NotEqual => value != condition.Value,
                Compare.Less => value < condition.Value,
                Compare.LessOrEqual => value <= condition.Value,
                Compare.Greater => value > condition.Value,
                Compare.GreaterOrEqual => value >= condition.Value,
                _ => false,
            };

        // A rule without conditions never holds.
        return conditions.Count > 0 && (any ? conditions.Any(Test) : conditions.All(Test));
    }

    private void Apply(GridBase? grid, Dictionary<(string Setting, IDeviceHandle Device), (double Value, string Rule)> wanted)
    {
        foreach (var (key, held) in _held.ToList())
        {
            if (wanted.ContainsKey(key))
            {
                continue;
            }

            // The setting is registered: a hold only exists for one that was.
            Guard(held.Rule, () =>
            {
                var setting = AutomationRegistry.FindSetting(key.Setting)!;
                var context = new RuleContext(grid, key.Device);
                if (!setting.CanWrite(context, held.Before))
                {
                    return;
                }

                // Removed before writing, so that a write that throws is not tried again.
                _held.Remove(key);
                Write(setting, context, held.Before);
            });
        }

        foreach (var (key, (value, rule)) in wanted)
        {
            Guard(rule, () =>
            {
                var setting = AutomationRegistry.FindSetting(key.Setting)!;
                var context = new RuleContext(grid, key.Device);
                if (!setting.CanWrite(context, value))
                {
                    return;
                }

                var before = _held.TryGetValue(key, out var held) ? held.Before
                    : setting.TryReadBeforeHold(context, out var recorded) ? recorded
                    : setting.Read(context);
                Write(setting, context, value);
                _held[key] = new Held(before, rule);
            });
        }
    }

    private void Write(Setting setting, in RuleContext context, double value)
    {
        var was = setting.Read(context);
        setting.Write(context, value);
        _changed |= setting.Read(context) != was;
    }

    private void Guard(string rule, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Fail(rule, exception);
        }
    }

    private void Fail(string rule, Exception exception)
    {
        if (_failed.Add(rule))
        {
            log($"Rule '{rule}' is disabled: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private record struct Latch(bool Active, int Seconds);

    private readonly record struct Held(double Before, string Rule);
}
