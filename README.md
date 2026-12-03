# Short Drive

Walk through your house to the garage, get in the car and drive down an endless desert road. A personal project, in the spirit of The
Long Drive, for PC and phone, optimized for phones. The car started as the Real House project's. What comes next is in [PLAN.md](PLAN.md).

## Tools

| What | Version / detail |
|---|---|
| Unity | 6000.0.85f1 |
| Render pipeline | URP 17.0.4 (`Assets/Settings`: `PC_RPAsset` for desktop, `Mobile_RPAsset` for Android) |
| Input | Input System only, read directly from keyboard, gamepad and touchscreen |
| Android | Unity's bundled SDK, NDK and OpenJDK; IL2CPP, ARM64, min API 26, landscape, Vulkan with a GLES3 fallback |

## Play

Open `Assets/Scenes/Drive.unity` and press Play. You start in your living room, facing the door to the garage. Open it,
get in the car and drive out of the open garage.

On foot, seen through your own eyes:

| Action | Keyboard and mouse | Gamepad | Phone |
|---|---|---|---|
| Walk | WASD | Left stick | Drag on the left side |
| Run | Shift | Press the left stick | Drag farther |
| Look | Mouse (click first, Esc lets go) | Right stick | Drag anywhere else |
| Open or shut what's in the middle of the view: a house door, or the car's door, hood or trunk | E | X | OPEN / CLOSE button |
| Get in, by an open front door | F | A | GET IN |
| With the trunk open: put what you hold in it, or take the last thing out | F | A | STOW |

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

The steering wheel turns with the front wheels, up to about 160 degrees at full lock.

The car's doors, hood and trunk swing shut on their own above 12 km/h.

The tank holds 45 L and lasts about 9 km. An empty tank stops the car. Every third building along the road is a gas station:
about two in five of the others are abandoned shops with a little food and water on the shelves. Look at a tin or bottle and
press the use button to take it, then open the trunk (E) and press the stow button (F) to put it in, or to take something out. E only opens and shuts the trunk, so you can close it with food inside. There is
some food and water at home too, on the kitchen counter and the garage shelves.

Food and water meters drain as you drive, and the need for the toilet builds up. Nothing bad happens when they run out: it's
just a nudge to stop. Hold a tin or bottle and press Q (Y on a gamepad, EAT or DRINK on a phone) to use it, and look at a
toilet, at home or in a gas station, and press the use button to go.

To fill up, park within 12 m of a pump, get out, look at it and press the use button (E, X or the on-screen button).

The sound is made up in code (`CarSound`), with no sound files: an engine that revs through four gears and stops with an empty
tank, tyre noise that grows with speed, and a soft wind.

## Play together

Two phones can share one world over the same wifi, or one phone's hotspot. No internet is needed. This is the first part
of the plan in [PLAN.md](PLAN.md): the phones connect, build the same world, see each other, share the car and everything in it,
and can get back in if the connection drops.

Press **TOGETHER** at the top left (or **T** on a keyboard).

- **Host a game** on one phone. It shows a join code, such as `42`, and its address.
- **Join a game** on the other. A game on the same network shows up in a list to tap. If the network won't let the phones
  find each other, type the host's code (the last number of its address, so `42` means `192.168.1.42` when this phone is on
  `192.168.1.x`) or a whole address, and press JOIN.

A phone that joins starts again in the host's world, built from the host's seed, and arrives beside the host. One host and one
other phone at most. If the other phone leaves, or the host stops, the other phone just plays on alone.

Both of you walk about and see each other as a plain blue figure. **The host drives.** The other player gets in the passenger's
seat (through either front door, opened from outside), looks about from it, and gets out when the car has nearly stopped.
They can open and shut the car's doors and trunk, which the host's phone decides. The car on the other phone is only a picture
that follows the host's: it moves a tenth of a second late, but smoothly.

Everything else in the world is shared too, and the host's phone decides it: items on shelves (if you both reach for the same
one, only one of you gets it), the trunk's contents, the house's doors, the till drawers, the pump and the toilet. The food, water
and toilet meters are one set for both of you. What is in your hands is your own.

**TOGETHER > CONNECTION** shows how the connection is doing: updates a second, the longest gap, how late the other phone's
reports run and how far behind it draws things to keep them smooth (a poor hotspot makes this grow, up to 0.4 seconds), and a
summary of the session with the battery. It can still be read on the first screen after a game ends.

If the other phone's connection drops, it says so and keeps trying to get back in for 30 seconds, staying where it was (in its
seat, if it was in one); the host carries on, and sees the other player again when they're back. After that it plays on alone, and
**GO BACK TO THE GAME** on the TOGETHER screen tries again. If the host's game ends, the other phone gets the car as its own.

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

## Change the icon

`Tools/make_icon.py` renders the car on a desert road into `Assets/Icon`. It builds the car from the script above, so
run it again after changing the car's shape:

```bash
blender -b --factory-startup -P Tools/make_icon.py
```

Building the APK, or **Short Drive > Set Up Project**, puts the pictures into the player settings.

## Tune the world

Select `Assets/World/WorldSettings.asset` and change values while the game is playing. The world rebuilds around you,
and the values are kept after you stop.

| Group | Settings |
|---|---|
| Road | width, how far and how often it bends, how much it rises and falls, straight start |
| Land | big hills, small bumps, level verge beside the road, how quickly hills rise from it |
| Scenery | rocks, cacti and scrub per 96 m square, distance between buildings |
| View | `viewDistance`, the biggest cost on a phone. The fog (Lighting settings, 220 to 375 m) must close before it |

The car's power, top speed, brakes and steering are on the **Car** object's `CarController`. `Set Up Project` rebuilds the
scene, so put values you want to keep in `CarController.cs`.

## Graphics

| Where | Settings | Looks |
|---|---|---|
| PC, and Play in the editor | `Assets/Settings/PC_RPAsset.asset` | sharp soft shadows, 4x anti-aliasing, full resolution, ambient occlusion |
| Phone | `Assets/Settings/Mobile_RPAsset.asset` | no shadows, 80% resolution |

## How it works

| File | What it does |
|---|---|
| `Scripts/World/WorldShape.cs` | The road's path, ground height and building spots, as pure functions of position |
| `Scripts/World/TileBuilder.cs` | Meshes for one square of land or one stretch of road |
| `Scripts/World/WorldStreamer.cs` | Loads squares round the player, drops old ones, and moves the world back every 1 km |
| `Scripts/World/HomeBuilder.cs` | The house, from the floor plan in [Docs/starter-house.svg](Docs/starter-house.svg) |
| `Scripts/World/Home.cs`, `HouseDoor.cs` | Places in the house, and its doors |
| `Scripts/Openable.cs` | What the house's doors and the car's parts have in common |
| `Scripts/World/Noise.cs` | Seeded noise that never repeats |
| `Scripts/World/DesktopLooks.cs` | Shows the PC graphics when playing in the editor |
| `Scripts/Car/` | Car physics, the parts that open, all controls and the camera |
| `Scripts/Player/Walker.cs` | Walking, aiming at things that open, and getting in and out |
| `Scripts/Net/Together.cs` | Playing together: host, search, join, leave. Lives across scene reloads, made when first asked for |
| `Scripts/Net/TogetherNetwork.cs`, `TogetherDiscovery.cs` | Mirror's network manager and LAN discovery, set up for two phones, and the messages they send |
| `Scripts/Net/LinkStats.cs`, `Fault.cs` | How the other phone's reports arrive, and the delay to draw them at; a bad connection made on purpose for tests |
| `Scripts/Net/Shared.cs` | Taking things, the trunk, eating, the pump, doors and tills: asked of the host, done by the host |
| `Scripts/Net/Companion.cs`, `Timeline.cs`, `PersonBody.cs` | Keeps the other player and the car in step: what each phone sends, the smooth playback of what's heard, and the other player's body |
| `Scripts/Net/TogetherScript.cs` | Parts a phone plays by itself (walk, get in, drive) for the two-copy test |
| `Scripts/Net/TogetherMenu.cs`, `Scripts/Ui.cs` | The play-together screen, and the boxes and text it's drawn from |
| `Scripts/Net/JoinCode.cs`, `WorldDigest.cs` | Join codes and this phone's addresses; a fingerprint of a world, to check two phones built the same one |
| `Assets/Mirror/` | [Mirror](https://github.com/MirrorNetworking/Mirror) (MIT licence, v96.11.6), copied in without its examples and tests; only the KCP transport is used |
| `Editor/ProjectSetup.cs` | **Short Drive > Set Up Project**: textures, materials, car, player and scene, all from code |
| `Assets/Car/Models/build_car.py` | Blender script for the car |

The road always heads toward +Z and has one X for every Z, so it can bend but never loops back or branches.

## Tests

Window > General > Test Runner > PlayMode. An autopilot checks acceleration and drives 3 km along the road, and the
ground is checked never to cover the road. Walking tests cover opening each part, getting in and out, leaving the car far
behind, and the keyboard and touch controls. House tests cover each door, getting out in the garage, and walking from the
living room to the car and driving it onto the road. Together tests cover the join codes, the world a joining phone builds,
and the screen. Shared tests cover the smooth playback of a late car, the messages, arriving beside the host, the passenger's seat
and the host seeing the other player, and the shared-world tests cover each thing asked of the host, from both sides. Set `SHOTS_DIR` and run the tests with graphics to save pictures along the way.

Mirror can only be one host or one client in a program, so two phones talking can't be tested inside the editor. Instead,
`Tools/test-together.sh` builds a Linux player and runs two or three copies of it against each other on this computer:
joining, finding by broadcast, joining a different world, a different version, a full game, and either side leaving. Then two
copies walk about and each checks where the other is, one drives the car with the other riding beside, measuring how
steadily the car is shown, both reach for one item and share the trunk, meters and a door, and a phone loses its connection and
gets back in, and the drive is run again over a connection that loses and delays what it sends. With the editor closed:

```bash
Tools/test-together.sh                 # builds Builds/Linux/ShortDrive.x86_64 first
Tools/test-together.sh --no-build      # reuse the last build
Tools/test-together.sh --shots DIR     # also takes pictures of the screen, in small windows that open for a few seconds
```

It needs a display (it uses `:0` if `DISPLAY` is empty), though no window opens without `--shots`. Logs and reports are in
`Logs/together`. Building it switches the project's build target to Linux, and the next Android build switches it back.

`Tools/run-tests.sh [filter] [--pictures DIR]` runs them in batch mode with the sound routed to nothing, so music and videos
on your PC keep playing. `RenderChecks` photographs the shops, gas stations, plain buildings and the house, renders each view
twice a hair apart to flag shimmering surfaces (red maps are saved with the pictures), and lists any two faces sharing a
surface. Set `NO_SSAO=1` to take ambient occlusion out of those pictures.
