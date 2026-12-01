# Short Drive plan

A first-person driving game in the spirit of The Long Drive, for PC and phone, optimized for phones.

The loop: start at home, get in the car, drive, run low on fuel, stop at a building to find more, drive on.

## Built
- Endless desert road with hills, rocks, cacti, scrub and plain box buildings.
- A starter house with doors, an open garage with shelving, a wide driveway and simple furniture (step 7, draft 5).
- The car, with keyboard, gamepad and touch controls, and chase and driver's views.
- Walking in first person from home, and getting in and out of the car (step 5).
- A four-door car with a hood and trunk that open, and rounded mirrors (step 6).

## Steps, in order
1. ✅ **Set up the Unity project.** The project, scene, tests and Android build exist, and it is open from Unity Hub.
2. ✅ **Playtest** by hand. The first playtest was good, and so was the driving.
3. ✅ **Get the feel** right: the car's power, steering and brakes, and the camera.
4. ✅ **Terrain and road.** Noise terrain with some hills, and a randomly generated winding road like The Long Drive's.
   It always heads forward, with no full sideways turns. Tune `Assets/World/WorldSettings.asset` first.
5. ✅ **First person.** Walk around on foot and look through your own eyes. No human model to design: on foot is first
   person only, and driving keeps the chase view.
6. ✅ **Car, more like The Long Drive.** Hood, trunk and doors that open. Opening a door (E on PC) and getting in are
   separate actions. Four doors, an engine bay and a trunk.
7. ✅ **Starter house**, in place of the "home" box. The Long Drive style without copying it: simple shapes that run well,
   one floor, real-world size, 2 to 3 rooms plus a garage. Draft 5, built from
   [the floor plan](Docs/starter-house.svg).
8. **Buildings along the road**, generated as the road goes, random within set ranges. In this order:
   1. ✅ A random building: hollow, with an open doorway, windows, a flat roof and sometimes a porch.
   2. ✅ A gas station, with fuel: a gauge, an empty tank stops the car, and stations come often enough to reach.
      One building in every group of three is a station, with a canopy and two pumps that fill the tank for free.
   3. A shop.

## Later, if driving is fun
9. Engine and road sound.
10. Car parts that break.
11. Food, water and bathroom breaks. Hunger and thirst build up as you drive, and so does the need for the bathroom.
    Eat and drink from what you find in shops, and stop at a gas station or a roadside toilet to go.
12. Weather, day and night.
13. Branching roads.

## To decide
- How buildings are chosen (step 8). Proposal: each building spot picks a type from the world seed, with weighted
  chances and a guaranteed gas station in every group of a few spots. Driving back then shows the same buildings.
