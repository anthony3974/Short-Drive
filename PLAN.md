# Short Drive plan

A first-person driving game for PC and phone, optimized for phones. It's a fan game in the spirit of The Long Drive, not a
clone, and it's meant to be soothing and relaxing: no monsters or anything that chases you, just driving and finding things to do.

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
   3. ✅ A shop: abandoned and left to the desert, with a little food and water on its shelves. You carry the food out and put it in
      the car's trunk. The food needs the pickup and trunk below, so those come first.
      1. ✅ Picking things up: look at an item and take it, one at a time, and put it in the trunk.
      2. ✅ The trunk holds what you've put in it, and you can take it out again.
      3. ✅ The shop itself, with shelves and a few items on them, picked at random from the building's seed.
      4. ✅ Some starting food at home, in the kitchen or on the garage shelves, so the first trip has something to eat and drink.

## Later, if driving is fun
9. ✅ Engine and road sound, made up in code: an engine hum that climbs through four gears, tyre noise and a soft wind.
10. Car parts that break.
11. ✅ Food, water and bathroom breaks. A food meter and a separate water meter, each draining slowly as you drive, and a
    need for the bathroom that builds up too. Eating fills the food meter and drinking fills the water meter, so the shop
    and the house need water bottles as well as food. Nothing here is punishing: running low is a nudge to stop, not a
    way to lose.
    Eat and drink from what you find in shops, and stop at a gas station or a roadside toilet to go.
12. Weather, day and night.
13. Branching roads.

## Multiplayer (Co-op, Same Car)
Planning only; nothing here is built. Two phones, one car: both players sit in the same real car on a family drive, so they
share one virtual car in The Short Drive. It stays soothing, with no competing and nothing to lose.

- **Architecture:** host-authoritative. One phone (the host) runs the real vehicle physics, the world and the save. The second
  phone (the client) receives the car's state and renders it. No dedicated server is needed. The car is already one `Rigidbody`
  on four `WheelCollider`s (`CarController`), so the host keeps it as is and the client gets a copy with no physics running.
- **Connectivity:** local networking over the same wifi or a phone hotspot, with no internet required. The client finds the host by
  LAN discovery (the host broadcasts, the client lists what it hears) and, as a fallback for networks that block broadcasts, a
  short join code that is the host's address (for example the last digits of its IP, shown on the host's screen).
- **Library:** compare three, and take the simplest for a local host/client on Android.
  - *Mirror:* has LAN discovery built in (`NetworkDiscovery`), a UDP transport (KCP) that needs no online service, and
    `NetworkTransform` with built-in interpolation. Mature and widely used on Android.
  - *Netcode for GameObjects:* Unity's own, and it works on Unity 6. It runs over Unity Transport, but has no LAN discovery, so
    we'd write that ourselves. More set-up aimed at online services we don't need.
  - *Fish-Net:* fast, with a lot of features (prediction, an optional LAN discovery add-on). More than this needs, and it has a smaller community.
  - **Recommendation: Mirror.** It's the least work to get a host and client talking over a LAN, since discovery and
    interpolation are included. Revisit only if it gives trouble on Android.
- **Sync:** the host sends the car's position, rotation and velocity at a fixed rate (about 20 to 30 times a second). The client
  interpolates between the last updates, and extrapolates a little from the velocity if one is late, so motion is smooth. Physics
  runs on the host only: on the client the car's `Rigidbody` is kinematic and its wheel colliders are off. Wheel spin, steering
  angle and the engine sound's rpm are sent too, so the wheels, the steering wheel and the sound look right.
- **Roles (open question):** options to choose from.
  - (a) *Passenger:* the client rides along and looks around, with no controls. Simplest, and nothing can go wrong with input.
  - (b) *Shared controls:* one player steers, and the other has the gas and brake. The client sends its input to the host, which
    feeds it into `CarController` through `SetDrivingInput`, the same way touch input does now.
  - (c) *Swappable roles:* either player can hand over steering or the pedals at any time, such as with a button.
  - Suggestion: build (a) first, since it needs only one-way sync, then add (b) and (c) on top of the input path.
- **Milestones:**
  1. Two phones connect and see the same car. The host starts a game, the client finds it, and the car shows on both.
  2. The client sees smooth motion: interpolation tuned until the car doesn't jitter at driving speed.
  3. The client sends input, if shared controls are chosen (role (b) or (c)).
  4. Handle disconnect and reconnect: the host keeps driving if the client drops, and the client can rejoin from the same screen.
  5. Test on a real drive, with two phones in a moving car.
- **Risks:**
  - *Physics jitter:* the client shows the car late and in steps. Mitigate with interpolation and a little extrapolation,
    and by sending state in `FixedUpdate` on the host.
  - *Wifi drops:* a phone hotspot in a moving car can lag or disconnect. The game has to cope with a missing client without
    stopping, and rejoining has to be quick.
  - *Battery drain on the host:* it runs the physics, the world and the network, with the screen on. Keep the send rate low,
    and check heat and battery on a long drive. Hotspot use drains it too.
  - *Input lag in shared controls:* steering or braking arrives late. Test it on a real drive before settling on (b) or (c).

## To decide
- How buildings are chosen (step 8). Proposal: each building spot picks a type from the world seed, with weighted
  chances and a guaranteed gas station in every group of a few spots. Driving back then shows the same buildings.

## AI notes
Ideas for giving a drive more reasons to stop (2 Dec 2026). Today the only reason is food, water or fuel: the meters take 30 km
and 20 km to run low, and most buildings hold nothing worth the stop. Not decided or built; strongest first.
1. **Make stopping worth it.** A building could hold something you only get by going in: a note, a photo, a keepsake, or a
   radio that plays something. It fits a relaxing game and needs no new systems.
2. **Make buildings differ.** A general store, a diner or motel, a garage, and a lone house with a garden would each hold
   different things, and be bigger than today's boxes. Only a few types need extra rooms. A diner could serve a free meal
   that fills the food meter, which gives hunger a purpose.
3. **Make the meters matter a bit more.** Draining faster (say food over 15 km and water over 10 km) brings stops sooner. It
   is one number each in `Needs.cs`. Do it last: it makes stops necessary without making them interesting.
4. **Use the car parts idea (step 10).** If tyres wear or the engine runs hot, a garage becomes a real stop.

Suggestion: do 1 and 2 together.

## Hand tests to try
New checks only; the earlier ones are done and are tracked in the test-list artifact.
- [ ] With the trunk open, **F** puts what you hold in it or takes the last thing out, and **E** shuts it with food inside.
- [ ] Looking through the windscreen from the driver's seat, the sky is clear, with no grey haze.
- [ ] Shop and gas station counters have a till: **E** slides the drawer out and in. Every item on a shelf can be taken.
- [ ] Mirrors, sinks and the shower door don't shimmer or show stripes as you move.
- [ ] Washrooms have no grainy dark haze round the mirror, window or corners.
- [ ] In the driver's view, the steering wheel turns with the front wheels (clockwise for a right turn) and comes back to centre.
- [ ] On the phone, the engine, tyres and wind sound smooth, with no popping or crackling from the speaker, at idle, at speed and when braking.
