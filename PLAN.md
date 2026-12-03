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
- A rigged cartoon figure (`Assets/Player/Resources/StickFigure.fbx`, made by `Assets/Player/Models/build_stickman.py`): short,
  round and fat, with a big head on a short neck, two eyes, and Idle, Walk, Run, Wave, Sit and SitDrive clips. It is the other
  player's body (`PersonBody`): blue, scaled to a person's height standing, walking and running as fast as they move, with its
  head turning where they look, and sitting in the car with its hands in its lap or on the wheel. The clips play through a
  playable graph, with no animator controller. Wave isn't used yet.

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
Milestones 1 and 2 are built and tested; the rest is planning. Two phones, one car: both players sit in the same real car on a family drive, so they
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
- **Roles (decided):** the host drives, and the client is a full second player, not a seated passenger. Both walk around,
  go into houses and shops together, look at things, and get in and out of the same car. The client has no driving controls.
  Shared or swappable driving (the client sending steering and pedals to the host through `SetDrivingInput`) is a possible
  later step on the same connection.
- **What both players do:** each has a person on foot, can use doors, the trunk, the tills, items, sinks and the shower, and
  can take a seat in the car. Two seats are in use at once.
- **What else is synced:**
  - *The world:* the host sends the world seed once at join, and the client builds the same road and buildings. The host does not
    stream the world.
  - *Each player's position, facing and look direction,* so you can see each other. Each phone moves its own person and tells
    the host where it is. That is fine for a game with no competing.
  - *Who is in which seat,* or that someone is out walking.
  - *Anything either player can change* (doors, the trunk, till drawers, items picked up, put down or eaten, sinks, shower):
    each goes to the host as a request, the host applies it and tells both phones. Two players can't grab the same item.
  - *The needs meters (food, water, bathroom):* one shared set, since there is one car and one trip. Separate meters could come later.
- **Standing in a moving car:** while a player is in the car, their position is sent relative to the car, not the world, or they
  would slide about as it moves. A seated or standing passenger is a position inside the car's frame, and stepping out switches
  back to world positions. Get this right early: it is what separates this from plain on-foot sync.
- **Milestones:**
  1. ✅ Connect: a Host and Join screen. The host starts a game, the client finds it by discovery or the join code.
  2. ✅ Same world: the seed is sent at join and both phones build the same road and buildings.
  3. ✅ See each other: both people on foot, in sync.
  4. ✅ The car: the client sees the car move smoothly (interpolation tuned until it doesn't jitter at driving speed).
  5. ✅ Get in and out: two seats, with positions relative to the car while inside.
  6. ✅ Shared interactions: doors, trunk, items and meters, all through the host.
  7. ✅ Disconnect and reconnect: the host keeps driving if the client drops, and the client can rejoin from the same screen.
  8. ✅ Test on a real drive, with two phones in a moving car. Tried on two real phones in a car: it went well (no figures were written down).
- **Built so far (milestone 8):**
  - `LinkStats` measures how the other phone's reports arrive: how many a second, the longest gap and how many come late over the
    last five seconds, and for the whole session the total, the late ones, the longest gap, losses and the battery.
  - The delay the other phone's car and person are drawn behind is no longer fixed at a tenth of a second. It rises fast to ride
    out the worst recent gap (up to 0.4 s) and falls back slowly (0.04 s every second), so a poor hotspot gets a steady picture
    and a good wifi stays close. Time without any report counts as a gap, and coming back after a loss starts the figures afresh.
  - **CONNECTION** on the TOGETHER screen (while hosting or joined, while trying again, and on the first screen after a game)
    shows those figures, the round trip time, and the session summary, to read after a drive with no cable.
  - `Fault` makes a connection bad on purpose: `-together-bad <lost 0 to 1>,<delay ms>,<more ms at random>` on a Linux copy loses
    and delays what that phone sends, some of it out of order.
  - Tests: `Tests/LinkTests.cs` (the figures, the delay rising and falling, a 30-second bad connection drawn steadily) and a
    script run of the drive with 15% lost and 40 to 120 ms late on both copies: the car was shown at the right speed to within 2%,
    never off by more than 7%, and the delay rose to 0.27 s.
  - The real drive was tried afterwards and went well. The CONNECTION figures from it weren't recorded.
- **Built so far (milestones 1 and 2):**
  - Mirror v96.11.6 is copied into `Assets/Mirror` without its examples and tests (about 5 MB), with the KCP transport only.
    It isn't a Unity package, and copying it means nothing is fetched at build time. A host runs Mirror's host mode, so its
    own phone is also a client, which is how later steps will share objects.
  - `Scripts/Net/`: `Together` (host, search, join, leave; made when first asked for, kept across scene reloads), the network
    manager and discovery, join codes, and the screen (`TogetherMenu`, opened by the TOGETHER button at the top left or **T**).
  - The host sends one message on connect: the version and the world seed. A phone with a different seed reloads the scene with
    that seed (`Together.PendingSeed`, read by `WorldStreamer.Awake` on a copy of the settings, so the saved seed is kept). Every
    world is made from the seed alone, which is why two phones build the same land, road and buildings.
  - One host and one other phone: a third is turned away. A different version is refused, with a message.
  - Discovery asks on this network's own broadcast address (the all-networks one can go out the mobile data connection on a phone).
  - Tested by `Tests/TogetherTests.cs` in the editor, and by `Tools/test-together.sh`, which plays two or three copies of a Linux
    build against each other: world digests match, finding by broadcast, wrong version, full game, either side leaving.
- **Built so far (milestones 3 to 5):**
  - `Companion` (a scene object) sends about twenty times a second, unreliably so a late one never holds up the next: where this
    player is (in the world's own numbers, since each phone's scene origin moves about differently), which seat they are in, and
    where they look. The host also sends the car: pose, velocity, steering, pedal, fuel, distance and which parts are open.
    Seat is sent in every report, not once, so a lost report mends itself.
  - `Timeline` plays reports back a tenth of a second late, between the two that surround that moment. Its clock follows the
    quickest reports (late ones barely move it), so jitter doesn't show. If reports stop it carries on at the last speed for a
    quarter of a second, then holds. In the two-copy test the car is shown within 1% of its real speed on average, and 6% at worst.
  - The car on the other phone is `CarController.Remote`: no physics, wheel colliders off, moved by the host's reports. Its wheels
    turn and roll from the steering and speed, and its engine sound, fuel gauge and distance come from the host's.
  - A phone that joins arrives beside the host, or beside the passenger door if the host is driving, with the land there built at
    once (`WorldStreamer.Arrive`).
  - Seats: the host takes the driver's seat; the other player is always the passenger and only looks about (limited to 130 degrees
    sideways, 60 up or down). A person in a seat is drawn at that seat's eye point, which is the driver's mirrored, as a child of the
    car, so it moves with the car and never slides. A passenger leaving doesn't park the car.
  - The other phone's open/shut requests for the car's doors, hood and trunk go to the host (`PartMessage`), which refuses to open
    anything above 12 km/h. The part moves when the host's next report says so, so the car's state has one owner.
  - If the host goes, the car is the other phone's own again, and a passenger moves to the wheel.
  - Tests: `Tests/SharedTests.cs` plays one side and is told what the other would say; `Tools/test-together.sh` has two copies walk
    about, and one drive with the other riding, checking positions, seats and how steadily the car is shown.
- **Built so far (milestones 6 and 7):**
  - `Shared` turns each thing a player does to the world into a request. Alone, or on the host, it is decided at once; on the other
    phone it goes to the host (`AskMessage`), which decides and answers (`AnswerMessage`), and the phone does its own part (puts the
    item in its hands, says "Took the water"). One request at a time, so answers can't cross; no answer in three seconds and it gives up.
    The acts are: take an item, put in or take out of the trunk, eat or drink, the toilet, the pump, a door of the house, a till.
  - Two players reaching for one item: the host takes whichever asks first, and the other is told "Someone took that first".
  - What the host owns is sent back to the other phone with the car's report, so a lost one mends itself: the three meters, the
    house's five doors (one bit each), which tills are open (by building number) and the trunk's contents. The other phone's own
    driving no longer moves its meters. Taken items are sent whole when a phone joins, and one at a time after that.
  - Tills now stay as they were left, also when the shop is built again. Items taken stay gone, as before.
  - `Together` has a `Reconnecting` state. Losing the host (the game ends, the wifi drops, six seconds without a word) keeps the phone as
    a guest where it is, in its seat if it was in one, and tries again every two and a half seconds for 30. When it gets back,
    what was heard before is thrown away and the car and the other player are drawn from fresh reports. After 30 seconds it plays on
    alone (a passenger takes the wheel), and **GO BACK TO THE GAME AT <address>** on the TOGETHER screen tries again.
  - On the host, a phone that went quiet for 2.5 seconds is taken to have dropped, and a phone connecting is taken to be it
    coming back, so it takes its place. A third phone is still turned away while the other is talking.
  - Tests: `Tests/SharedWorldTests.cs`; the script covers the item race, the trunk, the meters, a door, a connection dropped and
    regained, a phone killed without a word and replaced, and giving up.
  - Open: houses and shops other than the first are single rooms with no doors, so the doors that are shared are the first house's
    five. The drawer of a till and taken items are the only state kept for roadside buildings.
- **Open questions:**
  - Whether the meters stay one shared set (the current plan) or become one per player.
  - Whether the client may sit in the driver's seat while the host is out (easy to allow; the car only moves when the host drives).
  - Whether the client may later drive.
- **Risks:**
  - *Physics jitter:* the client shows the car late and in steps. Mitigate with interpolation and a little extrapolation,
    and by sending state in `FixedUpdate` on the host.
  - *Sliding in the car:* a player's position relative to the car drifts or snaps when the car turns or brakes. Test early.
  - *Wifi drops:* a phone hotspot in a moving car can lag or disconnect. The game has to cope with a missing client without
    stopping, and rejoining has to be quick.
  - *Battery drain on the host:* it runs the physics, the world and the network, with the screen on. Keep the send rate low,
    and check heat and battery on a long drive. Hotspot use drains it too.
  - *Interaction races:* two players act on the same item or door at once. The host settles it, and the loser's request is ignored.

## To decide
- Every game uses the seed in `WorldSettings` (1), so two phones already have the same world and a joining phone looks
  unchanged. A fresh seed for each new game would make worlds differ (and make the join visible). It needs a place to keep
  the seed between runs, so it waits for a save.
- How buildings are chosen (step 8). Proposal: each building spot picks a type from the world seed, with weighted
  chances and a guaranteed gas station in every group of a few spots. Driving back then shows the same buildings.

## AI notes
Ideas for giving a drive more reasons to stop (2 Dec 2026). Today the only reason is food, water or fuel: the meters take 15 km
and 10 km to run low (made twice as fast on 2 Dec, from 30 and 20; the toilet is still 25), and most buildings hold nothing worth the stop. Not decided or built; strongest first.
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
- [x] **The real drive** (milestone 8, done: "test is good"). Two phones in one car, one the host on the other's hotspot (and then the other way round, or
      a third phone's hotspot). Drive for 20 minutes or more over mixed roads, with the passenger phone on foot and in the seat, and
      in and out of mobile signal if you can. Then on both phones open **TOGETHER > CONNECTION** (it is on the first screen after
      a game too) and write down: updates a second (about 20 is right), the longest gap, the late share, the delay it ended on,
      times the other phone was lost, and the battery change. Also say whether the car ever looked jerky, jumped, or ran ahead
      or behind, and whether anything you did on one phone didn't happen on the other.
- [ ] Playing together, on two real phones: **TOGETHER > HOST A GAME** on one shows a join code and address, and **JOIN A GAME**
      on the other lists the game within a few seconds. Tapping it says "Joined the game" and the button reads "TOGETHER 2 PLAYERS".
- [ ] The same with one phone's hotspot (the other phone on it, and the host being the hotspot phone, then the other way round).
- [ ] If the list stays empty on some network, typing the host's join code (such as `42`) and pressing JOIN works.
- [ ] Stopping the game on one phone gives the other "Lost the other phone", and it can carry on alone or join again.
- [ ] Both reach for the same item at once: only one of you gets it, and the other sees "Someone took that first". It's gone on both phones.
- [ ] Put something in the trunk from one phone and take it out from the other. The trunk and the food, water and toilet meters
      are the same on both phones, and eating on one fills the meter on both. The fuel gauge is the same too, and the pump fills the host's car.
- [ ] Open the house's doors from each phone: both phones see them swing. Open a till at a gas station or shop from each phone.
- [ ] Turn wifi off on the other phone for a few seconds, in the open and then in the car's seat: "Lost the other phone. Trying to get back in..."
      shows, the host drives on, and when the wifi is back the other phone is in the game again where it was, with the car and the host drawn right.
- [ ] Leave the other phone's wifi off for more than 30 seconds: it plays on alone, then **GO BACK TO THE GAME** gets it back in.
- [ ] Two phones together, both on foot: each sees the other as a blue figure that walks and turns with them, with no stepping.
      The phone that joins starts beside the host, wherever the host is.
- [ ] The host gets in and drives. The other phone sees the car move smoothly, with its wheels turning, and the steering wheel
      and the speed and fuel gauges match the host's. Look for jerks at 50 and 100 km/h, and on a hotspot.
- [ ] The other player opens a front door of the parked car (**E** or OPEN), gets in (**F** or GET IN), and sits in the passenger's
      seat looking about by dragging or with the mouse. The host sees them in the seat. The host also sees them sitting still
      as the car drives off, with no sliding when it brakes or turns.
- [ ] The other player can't get out while the car moves ("Wait until the car stops"), and gets out at their own door when it has stopped.
- [ ] While the other player is in the car, the host gets out and walks about; the car stays still and the passenger stays in.
- [ ] Stop the game on the host while the other phone is riding: that phone gets the wheel and can drive on alone.
- [ ] Tapping TOGETHER, walking and the car's touch buttons don't fight: the button works while walking, and nothing moves under the open screen.
- [ ] With the trunk open, **F** puts what you hold in it or takes the last thing out, and **E** shuts it with food inside.
- [ ] Looking through the windscreen from the driver's seat, the sky is clear, with no grey haze.
- [ ] Shop and gas station counters have a till: **E** slides the drawer out and in. Every item on a shelf can be taken.
- [ ] Mirrors, sinks and the shower door don't shimmer or show stripes as you move.
- [ ] Washrooms have no grainy dark haze round the mirror, window or corners.
- [ ] In the driver's view, the steering wheel turns with the front wheels (clockwise for a right turn) and comes back to centre.
- [ ] On the phone, the engine, tyres and wind sound smooth, with no popping or crackling from the speaker, at idle, at speed and when braking.
