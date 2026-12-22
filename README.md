# Sold As Seen

A car-combat prototype. It's 1981 in a volcanic, abandoned corner of a fictional Oregon.
You bought a retired patrol cruiser at auction, and everyone thinks you're a cop.

This build answers one question: **is driving and shooting fun?**
One valley, one cruiser, one smuggler's pickup. All shapes and sounds are placeholders made in code.

## Run it

You need **Godot 4.8 (.NET build)** and the **.NET 10 SDK**.
Import `project.godot` in Godot, then press F5.

| | Keyboard / mouse | Gamepad |
|---|---|---|
| Drive | WASD or arrows | Triggers, left stick |
| Handbrake | Space | B |
| Fire | Left click, Ctrl or J | A |
| Siren | F | X |
| Camera / look back | C / V | Y / left shoulder |
| Flip upright (when slow) | T | D-pad up |
| Restart / pause | R / Esc | Back / Start |

## How it plays

- **Damage** goes armour, then the part behind it, then the hull. Front: engine. Rear: fuel tank,
  which takes half the hull with it. Sides: that side's tyres.
- **The siren** wears down the other driver's nerve while they believe you're police. Belief fades
  the longer they hear it, and with every hit you land. Hurt drivers scare faster.
- **You win** by wrecking the pickup, or by scaring it off and letting it get away.
- **Ash** rolls in partway through the fight and cuts how far everyone can see, the AI included.
- **Mud** is the short way round, with less than half the grip of the road.

## Where things are

| | |
|---|---|
| `src/Game.cs` | Sets up the encounter, ash and endings. Start reading here. |
| `src/Vehicles/VehicleSpec.cs` | Every handling, armour and gun number. **Tune here.** |
| `src/Vehicles/Vehicle.cs` | Raycast suspension, tyres, crashes |
| `src/Combat/` | Damage rules, siren bluff, gun |
| `src/Driving/` | Player input and the AI driver |
| `src/World/` | Roads, terrain, scenery. All rays go through `Ray.cs`; its comment says why. |
| `src/Presentation/` | HUD, camera, ash, effects, generated sounds |

## Tests

Plays the real game with scripted input, faster than real time:

```bash
dotnet build
godot --headless --fixed-fps 60 -- --smoke-test
```

`--smoke-test=` also takes one part: `rules`, `handling`, `gunnery`, `battle`, `siren` or `controls`.
The last two need a fresh game, so they only run by name.

> Studio motto #001: Code shall remain understandable to whichever AI inherits this mess.
