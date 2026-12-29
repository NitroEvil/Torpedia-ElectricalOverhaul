using System.Collections.Concurrent;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// The registry of everything rules can refer to. Register from a mod's OnLoad.
/// </summary>
public static class AutomationRegistry
{
    /// <summary>
    /// What an idle device in standby draws, in kW, unless its def or the device itself declares another figure.
    /// </summary>
    public const float DefaultStandbyPower = 0.1f;

    private static readonly ConcurrentDictionary<string, float> _standby = new();
    private static readonly ConcurrentDictionary<string, Signal> _signals = new();
    private static readonly ConcurrentDictionary<string, Setting> _settings = new();
    private static readonly ConcurrentDictionary<string, Command> _commands = new();

    /// <summary>
    /// Adds a signal. Throws when its id is already taken by a signal.
    /// </summary>
    public static void Register(Signal signal) => Add(_signals, signal.Id, signal);

    /// <summary>
    /// Adds a setting. Throws when its id is already taken by a setting.
    /// </summary>
    public static void Register(Setting setting) => Add(_settings, setting.Id, setting);

    /// <summary>
    /// Adds a command. Throws when its id is already taken by a command.
    /// </summary>
    public static void Register(Command command) => Add(_commands, command.Id, command);

    /// <summary>
    /// Declares what devices of the def <paramref name="defId"/> draw in standby, for one that needs more than
    /// <see cref="DefaultStandbyPower"/>, such as one with a built-in light. A later call for the same def wins.
    /// Call from a mod's OnLoad. A device whose normal idle draw is no higher than this is never put in standby.
    /// </summary>
    /// <param name="defId">The id of the device def.</param>
    /// <param name="kilowatts">The draw in standby, 0 or more.</param>
    public static void SetStandbyPower(string defId, float kilowatts)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(kilowatts);
        _standby[defId] = kilowatts;
    }

    /// <summary>
    /// What devices of the def <paramref name="defId"/> draw in standby, in kW.
    /// </summary>
    public static float GetStandbyPower(string defId) => _standby.GetValueOrDefault(defId, DefaultStandbyPower);

    internal static Signal? FindSignal(string id) => _signals.GetValueOrDefault(id);

    internal static Setting? FindSetting(string id) => _settings.GetValueOrDefault(id);

    internal static Command? FindCommand(string id) => _commands.GetValueOrDefault(id);

    private static void Add<T>(ConcurrentDictionary<string, T> map, string id, T item)
    {
        if (!map.TryAdd(id, item))
        {
            throw new ArgumentException($"{typeof(T).Name} '{id}' is already registered.");
        }
    }
}
