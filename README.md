# Short Drive

Walk out of the house, get in the car and drive down an endless desert road. A personal project, in the spirit of The
Long Drive, for PC and phone, optimized for phones. The car started as the Real House project's. What comes next is in [PLAN.md](PLAN.md).

## Tools

| What | Version / detail |
|---|---|
| Unity | 6000.0.85f1 |
| Render pipeline | URP 17.0.4 (`Assets/Settings`: `PC_RPAsset` for desktop, `Mobile_RPAsset` for Android) |
| Input | Input System only, read directly from keyboard, gamepad and touchscreen |
| Android | Unity's bundled SDK, NDK and OpenJDK; IL2CPP, ARM64, min API 26, landscape, Vulkan with a GLES3 fallback |

## Play

Open `Assets/Scenes/Drive.unity` and press Play. You start on foot outside home, looking at the car.

On foot, seen through your own eyes:

| Action | Keyboard and mouse | Gamepad | Phone |
|---|---|---|---|
| Walk | WASD | Left stick | Drag on the left side |
| Run | Shift | Press the left stick | Drag farther |
| Look | Mouse (click first, Esc lets go) | Right stick | Drag anywhere else |
| Open or shut the door, hood or trunk in the middle of the view | E | X | OPEN / CLOSE button |
| Get in, by an open front door | F | A | GET IN |

Driving:

| Action | Keyboard | Gamepad | Phone |
|---|---|---|---|
| Gas / brake, then reverse | W / S | Right / left trigger | GAS / BRAKE |
| Steer | A / D | Left stick | < / > |
| Handbrake | Space | B | |
| Put the car back on the road | R | Y | RESET |
| Chase or driver's view | C | X | VIEW |
| Open or shut your door (open only when nearly stopped) | E | RB | CLOSE DOOR |
| Get out, once nearly stopped (opens the door) | F | A | GET OUT |

Doors, hood and trunk swing shut on their own above 12 km/h.

## Build for a phone

With the editor closed:

```bash
Tools/android-build.sh             # makes Builds/Android/ShortDrive.apk
Tools/android-build.sh --install   # also installs and starts it on a USB-connected phone
```

## Change the car

The car is made by `Assets/Car/Models/build_car.py`; there is no `.blend` file. Edit the script, then rebuild the model
from the project folder:

```bash
blender -b --factory-startup -P Assets/Car/Models/build_car.py                       # writes Car.fbx
blender -b --factory-startup -P Assets/Car/Models/build_car.py -- --render /tmp/car  # also saves pictures
```

If you add, remove or rename a part, run **Short Drive > Set Up Project** too.

## Tune the world

Select `Assets/World/WorldSettings.asset` and change values while the game is playing. The world rebuilds around you,
and the values are kept after you stop.

| Group | Settings |
|---|---|
| Road | width, how far and how often it bends, how much it rises and falls, straight start |
| Land | big hills, small bumps, level verge beside the road, how quickly hills rise from it |
| Scenery | rocks, cacti and scrub per 96 m square, distance between buildings |
| View | `viewDistance`, the biggest cost on a phone. The fog (Lighting settings, ends at 370 m) must close before it |

The car's power, top speed, brakes and steering are on the **Car** object's `CarController`. `Set Up Project` rebuilds the
scene, so put values you want to keep in `CarController.cs`.

## How it works

| File | What it does |
|---|---|
| `Scripts/World/WorldShape.cs` | The road's path, ground height and building spots, as pure functions of position |
| `Scripts/World/TileBuilder.cs` | Meshes for one square of land or one stretch of road |
| `Scripts/World/WorldStreamer.cs` | Loads squares round the player, drops old ones, and moves the world back every 1 km |
| `Scripts/World/Noise.cs` | Seeded noise that never repeats |
| `Scripts/Car/` | Car physics, the parts that open, all controls and the camera |
| `Scripts/Player/Walker.cs` | Walking, aiming at the car's parts, and getting in and out |
| `Editor/ProjectSetup.cs` | **Short Drive > Set Up Project**: textures, materials, car, player and scene, all from code |
| `Assets/Car/Models/build_car.py` | Blender script for the car |

The road always heads toward +Z and has one X for every Z, so it can bend but never loops back or branches.

## Tests

Window > General > Test Runner > PlayMode. An autopilot checks acceleration and drives 3 km along the road, and the
ground is checked never to cover the road. Walking tests cover opening each part, getting in and out, leaving the car far
behind, and the keyboard and touch controls. Set `SHOTS_DIR` and run the tests with graphics to save pictures along the way.
