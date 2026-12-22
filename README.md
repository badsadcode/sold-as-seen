# Sold As Seen

A car-combat prototype. It's 1981 in a volcanic, abandoned corner of a fictional Oregon.
You bought a retired patrol cruiser at auction, and everyone thinks you're a cop.

This build answers one question: **is driving and shooting fun?**
One valley, one cruiser, one smuggler's pickup. The cruiser is a real model; everything else is placeholder shapes and sounds made in code.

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
| Back on the road (when slow) | T | D-pad up |
| Tyre telemetry | F3 | |
| Restart / pause | R / Esc | Back / Start |

## How it plays

- **Damage** goes armour, then the part behind it, then the hull. Front: engine. Rear: fuel tank,
  which takes half the hull with it. Sides: that side's tyres.
- **The siren** wears down the other driver's nerve while they believe you're police. Belief fades
  the longer they hear it, and with every hit you land. Hurt drivers scare faster.
- **You win** by wrecking the pickup, or by scaring it off and letting it get away.
- **Ash** rolls in partway through the fight and cuts how far everyone can see, the AI included.
- **Mud** is the short way round, with a bit over half the grip of the road.

## How the cars drive

Big rear-wheel-drive sedans on soft springs. Nothing below is scripted; it comes out of three parts:

- `Tyre.cs`: grip builds as a tyre slips, peaks, then fades. Driving, braking and cornering share it.
- `Drivetrain.cs`: V8, torque converter, three-speed automatic, back wheels only.
- `Vehicle.cs`: springs, dampers and anti-roll bars decide how much weight each tyre carries.

Keys are on or off, so three helpers in `VehicleSpec` stand in for a careful driver: `SlideAssist` steers
into slides, `ThrottleAssist` eases off in wheelspin, and the brakes avoid locking. Set the first two to 0 for no mercy.

To tune: change `VehicleSpec.cs`, then run the road test before and after. It prints 0-60, braking, cornering and slides.

```bash
godot --headless --fixed-fps 60 -- --lab
```

## Where things are

| | |
|---|---|
| `src/Game.cs` | Sets up the encounter, ash and endings. Start reading here. |
| `src/Vehicles/VehicleSpec.cs` | Every handling, armour and gun number. **Tune here.** |
| `src/Vehicles/` | Suspension, tyres, drivetrain, crashes, looks |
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
The last two need a fresh game, so they only run by name. Add `--seed=N` for a different fight.

## Adding a car model

`tools/prepare_car.py` turns a one-piece model into a body and four wheels at real size. The wheel positions
at the top are for the patrol car; read them off the new model first.

> Studio motto #001: Code shall remain understandable to whichever AI inherits this mess.
