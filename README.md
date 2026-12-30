# Torpedia Electrical Overhaul

Mod for Torpedia that changes how power works on the player's submarine. Idle devices draw standby power, generators
follow demand, and the power figures are corrected. It also holds a rule engine, which other mods can build on.

It works on its own.
[Electrical Overhaul - Automation](https://github.com/NitroEvil/Torpedia-ElectricalOverhaulAutomation) is a separate mod
that adds an Automation Server on top of it.

In development.

## What changes

Only the submarine you play is affected. Every other vessel runs as the game has it.

- **Standby:** an idle device stays on and draws 0.1 kW, or 0.5 kW for the helm, the fabricator and the first aid
  station. This covers crafting devices, stoves, oxygen and first aid stations, helms, turrets, torpedo tubes, engines,
  diving planes, ballast tanks and sprinkler pumps.
- **Generators:** they burn only the fuel needed to run the vessel and fill its batteries, and none while docked. A
  generator with no battery to fill runs at full output.
- **Vessel information:** the rows **Power Use**, **Batteries** and **Fuel Left** replace the game's two power rows.
  They show what you use out of what your generators can make, whether the batteries charge or drain, and how long
  the fuel lasts.
- **Generator tooltip:** it shows the power delivered and the fuel time at the rate fuel is burned now.

## Requirements

This is a code mod, so it needs the [TorpediaML](https://github.com/TorpediaML/TorpediaML) mod loader. Install
TorpediaML 0.7.0-preview.2 or later first and start the game with `TorpediaML.exe`. Started through `Torpedia.exe`
alone, the game cannot load this mod.

## Install

1. Download `electrical-overhaul-<version>.zip` from the
   [releases page](https://github.com/NitroEvil/Torpedia-ElectricalOverhaul/releases).
2. Extract the `ElectricalOverhaul` folder into `Documents\My Games\Torpedia\Mods`, not the game folder. Create the
   `Mods` folder if it is not there. The result must be
   `Documents\My Games\Torpedia\Mods\ElectricalOverhaul\mod.toml`.
3. Start the game with `TorpediaML.exe` and enable Electrical Overhaul in the mod list. Keep it above any mod that
   needs it.

## For modders

Download `electrical-overhaul-modders-<version>.zip` from a release and extract both files into your
`refs\` folder:

- `TorpediaElectricalOverhaul.dll` is the assembly your mod compiles against.
- `TorpediaElectricalOverhaul.xml` holds its documentation comments. Next to the DLL, it lets your IDE show
  them in IntelliSense. Your mod builds without it.

Reference the DLL:

```xml
<Reference Include="TorpediaElectricalOverhaul" HintPath="refs\TorpediaElectricalOverhaul.dll" Private="false" />
```

Add the dependency to the top level of your `mod.toml`. Use `>=` only: an upper bound deadlocks the
in-game updater when both mods update together.

```toml
requires = ["electrical-overhaul >= 0.1.0"]
```

- Electrical Overhaul must be above your mod in the game's Mods window.
- Never ship `TorpediaElectricalOverhaul.dll` with your mod. Assemblies load by name, first one wins.

Register your signals, settings and commands from `OnLoad` with `AutomationRegistry.Register`. Ids are
"modid.name" and are saved in players' rules, so never rename one.

### Standby power

Idle devices on the player's submarine stay on and draw standby power. For your own device:

- `AutomationRegistry.SetStandbyPower(defId, kilowatts)` declares what your device draws in standby. The default is 0.1 kW.
- Implement `IAutomatable` on your own device class to say when it is idle. It is in standby while `IsIdle` and
  `CanAutomate` are both true. Without it, your own class is never put in standby.
- A device that uses one of the game's classes, such as `ManufacturingDevice`, goes into standby as the game's own do.
- `PowerControl.IsInStandby(device)` says whether a device is drawing standby power now.

### Generators

- `PowerControl.Manages(device)` says whether this mod manages a device's power.
- `Throttle.LastShare(engine)` is the share of full output a generator last ran at.
- `GeneratorPower.FuelHours(grid)` is how many game hours a vessel's fuel lasts at the rate it is burned.

## Licence

[MIT](LICENSE)
