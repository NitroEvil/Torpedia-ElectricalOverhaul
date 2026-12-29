using TorpediaML;

namespace TorpediaElectricalOverhaul;

/// <summary>
/// Entry point of the mod.
/// </summary>
public sealed class ElectricalOverhaulMod : ITorpediaMod
{
    private const string _modId = "electrical-overhaul";

    /// <inheritdoc />
    public void OnLoad(ModContext context)
    {
        if (context.ModId != _modId)
        {
            context.LogError($"TorpediaElectricalOverhaul.dll belongs to the {_modId} mod only. Remove it from this mod and require {_modId} instead.");
            return;
        }

        PowerControl.Log = context.LogWarning;
        Standby.RegisterGameDevices();
        context.Harmony.PatchAll(typeof(ElectricalOverhaulMod).Assembly);
    }
}
