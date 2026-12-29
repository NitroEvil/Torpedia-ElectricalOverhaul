using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// How a signal's value is compared with a condition's value.
/// </summary>
public enum Compare
{
    /// <summary>
    /// Signal equals value.
    /// </summary>
    Equal,

    /// <summary>
    /// Signal differs from value.
    /// </summary>
    NotEqual,

    /// <summary>
    /// Signal is below value.
    /// </summary>
    Less,

    /// <summary>
    /// Signal is at most value.
    /// </summary>
    LessOrEqual,

    /// <summary>
    /// Signal is above value.
    /// </summary>
    Greater,

    /// <summary>
    /// Signal is at least value.
    /// </summary>
    GreaterOrEqual,
}

/// <summary>
/// A test of one signal.
/// </summary>
/// <param name="Signal">Signal id.</param>
/// <param name="Compare">The comparison.</param>
/// <param name="Value">What the signal is compared with.</param>
public sealed record Condition(string Signal, Compare Compare, double Value);

/// <summary>
/// A setting value held on the target devices while the rule is active.
/// </summary>
/// <param name="Setting">Setting id.</param>
/// <param name="Value">The value held.</param>
public sealed record Hold(string Setting, double Value);

/// <summary>
/// A command fired when a rule changes state.
/// </summary>
/// <param name="Command">Command id.</param>
/// <param name="Args">Arguments, in the order of the command's parameters.</param>
public sealed record CommandCall(string Command, IReadOnlyList<double> Args);

/// <summary>
/// One rule.
/// </summary>
public sealed record Rule
{
    /// <summary>
    /// Unique within its rule set.
    /// </summary>
    public string Id { get; init; } = "";

    /// <summary>
    /// Name shown to the player.
    /// </summary>
    public string Name { get; init; } = "";

    /// <summary>
    /// A disabled rule does nothing.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Id of the preset this rule comes from, or null for a player's own rule.
    /// </summary>
    public string? Preset { get; init; }

    /// <summary>
    /// Names the devices the rule acts on. The caller of the engine resolves it.
    /// </summary>
    public string Target { get; init; } = "";

    /// <summary>
    /// Whether one condition of a list is enough, instead of all of them.
    /// </summary>
    public bool MatchAny { get; init; }

    /// <summary>
    /// The rule becomes active when these hold.
    /// </summary>
    public IReadOnlyList<Condition> When { get; init; } = [];

    /// <summary>
    /// The rule becomes inactive when these hold. Empty means when <see cref="When"/> does not.
    /// </summary>
    public IReadOnlyList<Condition> Until { get; init; } = [];

    /// <summary>
    /// How many seconds <see cref="When"/> must hold before the rule becomes active.
    /// </summary>
    public int ForSeconds { get; init; }

    /// <summary>
    /// Settings held while active.
    /// </summary>
    public IReadOnlyList<Hold> Holds { get; init; } = [];

    /// <summary>
    /// Commands fired on becoming active.
    /// </summary>
    public IReadOnlyList<CommandCall> OnEnter { get; init; } = [];

    /// <summary>
    /// Commands fired on becoming inactive.
    /// </summary>
    public IReadOnlyList<CommandCall> OnExit { get; init; } = [];
}

/// <summary>
/// An ordered list of rules. A rule higher in the list wins over one below it.
/// </summary>
public sealed record RuleSet
{
    /// <summary>
    /// The data version this library reads and writes.
    /// </summary>
    public const int CurrentVersion = 1;

    /// <summary>
    /// The data version of these rules.
    /// </summary>
    public int Version { get; init; } = CurrentVersion;

    /// <summary>
    /// The rules, highest priority first.
    /// </summary>
    public IReadOnlyList<Rule> Rules { get; init; } = [];

    /// <summary>
    /// The rules as one XML element named "Rules": values in attributes, a child element for each rule,
    /// condition, hold, command and argument.
    /// </summary>
    public XElement Serialize() => new("Rules",
        new XAttribute(nameof(Version), Version),
        Rules.Select(rule => new XElement(nameof(Rule),
            new XAttribute(nameof(rule.Id), rule.Id),
            new XAttribute(nameof(rule.Name), rule.Name),
            new XAttribute(nameof(rule.Enabled), rule.Enabled),
            rule.Preset is null ? null : new XAttribute(nameof(rule.Preset), rule.Preset),
            new XAttribute(nameof(rule.Target), rule.Target),
            new XAttribute(nameof(rule.MatchAny), rule.MatchAny),
            new XAttribute(nameof(rule.ForSeconds), rule.ForSeconds),
            rule.When.Select(condition => Write(nameof(rule.When), condition)),
            rule.Until.Select(condition => Write(nameof(rule.Until), condition)),
            rule.Holds.Select(hold => new XElement(nameof(Hold),
                new XAttribute(nameof(hold.Setting), hold.Setting),
                new XAttribute(nameof(hold.Value), hold.Value))),
            rule.OnEnter.Select(call => Write(nameof(rule.OnEnter), call)),
            rule.OnExit.Select(call => Write(nameof(rule.OnExit), call)))));

    /// <summary>
    /// Reads rules written by <see cref="Serialize"/>. Returns false for malformed data and for data of a
    /// newer version. The caller keeps the original element in that case, so that nothing is lost.
    /// </summary>
    public static bool TryParse(XElement xml, [NotNullWhen(true)] out RuleSet? rules)
    {
        rules = null;
        try
        {
            if (xml.Name != "Rules" || (int?)xml.Attribute(nameof(Version)) is not { } version || version > CurrentVersion)
            {
                return false;
            }

            rules = new RuleSet { Version = version, Rules = [.. xml.Elements(nameof(Rule)).Select(ReadRule)] };
            return true;
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            return false;
        }
    }

    private static XElement Write(string name, Condition condition) => new(name,
        new XAttribute(nameof(condition.Signal), condition.Signal),
        new XAttribute(nameof(condition.Compare), condition.Compare),
        new XAttribute(nameof(condition.Value), condition.Value));

    private static XElement Write(string name, CommandCall call) => new(name,
        new XAttribute(nameof(call.Command), call.Command),
        call.Args.Select(arg => new XElement("Arg", new XAttribute("Value", arg))));

    private static Rule ReadRule(XElement xml) => new()
    {
        Id = (string?)xml.Attribute(nameof(Rule.Id)) ?? "",
        Name = (string?)xml.Attribute(nameof(Rule.Name)) ?? "",
        Enabled = (bool?)xml.Attribute(nameof(Rule.Enabled)) ?? true,
        Preset = (string?)xml.Attribute(nameof(Rule.Preset)),
        Target = (string?)xml.Attribute(nameof(Rule.Target)) ?? "",
        MatchAny = (bool?)xml.Attribute(nameof(Rule.MatchAny)) ?? false,
        ForSeconds = (int?)xml.Attribute(nameof(Rule.ForSeconds)) ?? 0,
        When = [.. xml.Elements(nameof(Rule.When)).Select(ReadCondition)],
        Until = [.. xml.Elements(nameof(Rule.Until)).Select(ReadCondition)],
        Holds = [.. xml.Elements(nameof(Hold)).Select(hold => new Hold(Text(hold, nameof(Hold.Setting)), Number(hold)))],
        OnEnter = [.. xml.Elements(nameof(Rule.OnEnter)).Select(ReadCall)],
        OnExit = [.. xml.Elements(nameof(Rule.OnExit)).Select(ReadCall)],
    };

    private static Condition ReadCondition(XElement xml) =>
        Enum.TryParse(Text(xml, nameof(Condition.Compare)), out Compare compare) && Enum.IsDefined(compare)
            ? new Condition(Text(xml, nameof(Condition.Signal)), compare, Number(xml))
            : throw new FormatException();

    private static CommandCall ReadCall(XElement xml) =>
        new(Text(xml, nameof(CommandCall.Command)), [.. xml.Elements("Arg").Select(Number)]);

    private static string Text(XElement xml, string name) => (string?)xml.Attribute(name) ?? throw new FormatException();

    private static double Number(XElement xml) => (double?)xml.Attribute("Value") ?? throw new FormatException();
}
