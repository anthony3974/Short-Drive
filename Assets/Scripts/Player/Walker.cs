using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// The player on foot, seen only through their own eyes (there is no body to draw), opening the house's doors and
    /// parts of the car, and getting in and out of it. The object stands at the feet. Input comes from <see cref="DriveInput"/> unless a test or script overrides
    /// it.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class Walker : MonoBehaviour
    {
        public const float BodyHeight = 1.8f, BodyRadius = 0.3f, EyeHeight = 1.65f;

        public CarController car;
        public CarParts parts;
        [Tooltip("Where the driver steps out, beside their door.")]
        public Transform exitPoint;
        public WorldStreamer world;
        public DriveInput input;

        [Tooltip("Metres per second.")]
        public float walkSpeed = 3f;
        public float runSpeed = 6f;
        [Tooltip("How near an open front doorway you must be to get in, in metres.")]
        public float doorReach = 1f;
        [Tooltip("How far away a part of the car can be opened from, in metres.")]
        public float aimReach = 3f;
        public float maxExitSpeedKmh = 5f;

        CharacterController controller;
        float yaw, pitch, fall;
        bool overridden, overrideRun;
        Vector2 overrideMove;

        public bool OnFoot { get; private set; }
        /// <summary>What's in the player's hands, if anything.</summary>
        public ItemKind? Held { get; private set; }
        public readonly Needs Needs = new();
        float lastOdometer = -1f;
        public Vector3 EyePosition => transform.position + Vector3.up * EyeHeight;
        public Quaternion Look => Quaternion.Euler(pitch, yaw, 0f);

        /// <summary>
        /// The door of the house, or part of the car, in the middle of the view, if it's near enough to open or shut and
        /// nothing is in front of it.
        /// </summary>
        public Openable AimedPart
        {
            get
            {
                if (!OnFoot) return null;
                var ray = new Ray(EyePosition, Look * Vector3.forward);
                Openable best = parts.Aimed(ray, aimReach, out float nearest);
                if (best != null && Hidden(ray, nearest, car.transform)) best = null;
                if (best == null) nearest = aimReach;
                foreach (var thing in Usable.All)
                    if (thing.Hit(ray, out float close) && close < nearest && !Hidden(ray, close, thing.transform))
                    {
                        best = thing;
                        nearest = close;
                    }
                var home = world.Home;
                if (home == null || !home.gameObject.activeInHierarchy) return best;
                foreach (var door in home.Doors)
                    if (door.Hit(ray, out float distance) && distance < nearest &&
                        !Hidden(ray, distance, door.transform))
                    {
                        best = door;
                        nearest = distance;
                    }
                return best;
            }
        }

        /// <summary>Picks something up. False, with a message, if the hands are full.</summary>
        public bool TakeInHand(ItemKind kind)
        {
            if (Held != null)
            {
                Notices.Say($"Your hands are full: put the {Held.Value.Name()} in the trunk first");
                return false;
            }
            Held = kind;
            Notices.Say($"Took the {kind.Name()}");
            return true;
        }

        bool wasHungry, wasThirsty, neededToilet;

        // A word, once, as each meter runs low.
        void Remind()
        {
            if (Needs.Hungry && !wasHungry) Notices.Say("You're getting hungry");
            else if (Needs.Thirsty && !wasThirsty) Notices.Say("You're getting thirsty");
            else if (Needs.NeedsToilet && !neededToilet) Notices.Say("You could do with a toilet");
            wasHungry = Needs.Hungry;
            wasThirsty = Needs.Thirsty;
            neededToilet = Needs.NeedsToilet;
        }

        /// <summary>Eats or drinks what's in the hands.</summary>
        public void Consume()
        {
            if (Held == null)
            {
                Notices.Say("Nothing in your hands to eat or drink");
                return;
            }
            var kind = Held.Value;
            if (!Needs.Consume(kind))
            {
                Notices.Say(kind == ItemKind.Food ? "You're not hungry" : "You're not thirsty");
                return;
            }
            Held = null;
            Notices.Say(kind == ItemKind.Food ? "Ate the food" : "Drank the water");
        }

        /// <summary>
        /// What the stow button does when aimed at this, or null if nothing: an open trunk takes what's in the hands, or
        /// gives something back. The use button only opens and shuts it, so it can be closed with food inside.
        /// </summary>
        public string StowPrompt(Openable aimed, bool brief = false)
        {
            if (aimed != parts.trunk || !aimed.IsOpen) return null;
            if (Held != null) return brief ? "put in trunk" : $"put the {Held.Value.Name()} in the trunk";
            if (parts.Stored.Count > 0)
                return brief ? "take out" : $"take the {parts.Stored[^1].Name()} out of the trunk";
            return null;
        }

        /// <summary>Does what the stow button does when aimed at this.</summary>
        public void Stow(Openable aimed)
        {
            if (StowPrompt(aimed) == null) return;
            if (Held != null)
            {
                if (parts.Stored.Count >= parts.trunkCapacity)
                {
                    Notices.Say("The trunk is full");
                    return;
                }
                parts.Stored.Add(Held.Value);
                Notices.Say($"Put the {Held.Value.Name()} in the trunk");
                Held = null;
            }
            else
            {
                Held = parts.Stored[^1];
                parts.Stored.RemoveAt(parts.Stored.Count - 1);
                Notices.Say($"Took the {Held.Value.Name()} out of the trunk");
            }
        }

        /// <summary>Does what the use button does when aimed at this: opens or shuts it.</summary>
        public void Use(Openable aimed) => aimed.Toggle();

        // Whether anything solid, other than the thing itself, is in the way.
        bool Hidden(Ray ray, float distance, Transform thing)
        {
            foreach (var hit in Physics.RaycastAll(ray, distance - 0.05f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(thing) && hit.collider != controller) return true;
            return false;
        }

        /// <summary>Standing by a front door that's open.</summary>
        public bool CanGetIn => OnFoot && (AtDoorway(parts.driverDoor, DriverSpot) ||
                                           AtDoorway(parts.passengerDoor, PassengerSpot));

        // Where someone stands beside each front door, in the car's space.
        Vector3 DriverSpot => car.transform.InverseTransformPoint(exitPoint.position);
        Vector3 PassengerSpot => Vector3.Scale(DriverSpot, new Vector3(-1f, 1f, 1f));

        bool AtDoorway(CarPart door, Vector3 spot)
        {
            if (!door.IsOpen) return false;
            var away = car.transform.TransformPoint(spot) - transform.position;
            if (Mathf.Abs(away.y) > 1.5f) return false;
            away.y = 0f;
            return away.sqrMagnitude <= doorReach * doorReach;
        }

        /// <summary>True when driving slowly enough to step out.</summary>
        public bool CanGetOut => !OnFoot && car.Body.linearVelocity.magnitude * 3.6f <= maxExitSpeedKmh;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            controller.enabled = OnFoot;
        }

        public void SetWalkingInput(Vector2 move, bool run)
        {
            overridden = true;
            overrideMove = Vector2.ClampMagnitude(move, 1f);
            overrideRun = run;
        }

        /// <summary>Turns to a compass heading in degrees (0 is +Z), looking level.</summary>
        public void Face(float heading)
        {
            yaw = heading;
            pitch = 0f;
        }

        /// <summary>Turns to look at a point in the scene.</summary>
        public void LookToward(Vector3 point)
        {
            var to = point - EyePosition;
            yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
        }

        /// <summary>On foot in the living room, looking toward the garage, where the car is left parked.</summary>
        public void StartAtHome()
        {
            car.Park();
            Stand(world.Home.StartFeet, world.Home.StartHeading);
        }

        /// <summary>Puts the player on foot at a place in the scene.</summary>
        public void Stand(Vector3 feet, float heading)
        {
            OnFoot = true;
            Face(heading);
            MoveTo(feet);
        }

        public void GetIn()
        {
            OnFoot = false;
            controller.enabled = false;
            car.TakeWheel();
        }

        /// <summary>
        /// Opens the driver's door and steps out, or uses the other front door, the back or the front if that's blocked.
        /// False when moving too fast or there's no room anywhere.
        /// </summary>
        public bool TryGetOut()
        {
            if (!CanGetOut) return false;
            var body = car.transform;
            var ways = new (Vector3 spot, CarPart door)[]
            {
                (DriverSpot, parts.driverDoor), (PassengerSpot, parts.passengerDoor),
                (new Vector3(0f, 0f, -3f), null), (new Vector3(0f, 0f, 3f), null),
            };
            foreach (var (spot, door) in ways)
            {
                if (!FindFooting(body.TransformPoint(spot), out var feet) || WallBetween(feet)) continue;
                if (door != null) door.Open();
                car.Park();
                var forward = body.forward;
                Stand(feet, Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg);
                return true;
            }
            return false;
        }

        // Stepping out mustn't put anyone through a wall of the house.
        bool WallBetween(Vector3 feet)
        {
            var home = world.Home;
            if (home == null || !home.gameObject.activeInHierarchy) return false;
            var from = car.transform.TransformPoint(Vector3.up);
            var to = feet + Vector3.up - from;
            return home.Clear(from, to.normalized, to.magnitude) < to.magnitude;
        }

        // The ground under a spot beside the car, if a person fits there.
        bool FindFooting(Vector3 near, out Vector3 feet)
        {
            feet = default;
            float best = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(near + Vector3.up * 1.5f, Vector3.down, 5f, ~0,
                         QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(car.transform) || hit.distance >= best) continue;
                best = hit.distance;
                feet = hit.point + Vector3.up * 0.05f;
            }
            if (best == float.MaxValue) return false;

            // Start a little off the ground, so a slope doesn't count as being in the way.
            var low = feet + Vector3.up * (BodyRadius + 0.25f);
            var high = feet + Vector3.up * (BodyHeight - BodyRadius);
            return !Physics.CheckCapsule(low, high, BodyRadius, ~0, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Stands the player on top of the land again, after it has been rebuilt.</summary>
        public void StandOnGround()
        {
            var at = transform.position;
            at.y = world.Shape.Height(world.OriginX + at.x, world.OriginZ + at.z) + 0.05f;
            // Indoors, the floor stands a little above the ground.
            if (world.Home != null && world.Home.Contains(at) && world.Home.Plan(at).y > Home.GarageEnd)
                at.y = world.Home.transform.position.y + Home.FloorHeight + 0.05f;
            MoveTo(at);
        }

        /// <summary>Moves the player with the world (origin shift).</summary>
        public void Shift(Vector3 by) => MoveTo(transform.position + by);

        // The CharacterController keeps its own position, so it's off while the object is moved.
        void MoveTo(Vector3 feet)
        {
            controller.enabled = false;
            transform.position = feet;
            controller.enabled = OnFoot;
            fall = 0f;
        }

        void Update()
        {
            // The meters move with the car, wherever the player is.
            float odometer = car.Odometer;
            if (lastOdometer >= 0f) Needs.Drive(odometer - lastOdometer);
            lastOdometer = odometer;
            Remind();
            if (!OnFoot) return;
            var move = Vector2.zero;
            bool run = false;
            if (overridden)
            {
                move = overrideMove;
                run = overrideRun;
            }
            else if (input != null)
            {
                move = input.Move;
                run = input.Run;
                yaw = Mathf.Repeat(yaw + input.Look.x, 360f);
                pitch = Mathf.Clamp(pitch - input.Look.y, -85f, 85f);
            }

            var velocity = Quaternion.Euler(0f, yaw, 0f) * new Vector3(move.x, 0f, move.y) *
                           (run ? runSpeed : walkSpeed);
            // A steady push down while grounded keeps the feet on the ground going downhill.
            fall = controller.isGrounded ? -4f : fall - 9.81f * Time.deltaTime;
            velocity.y = fall;
            controller.Move(velocity * Time.deltaTime);

            var at = transform.position;
            if (at.y < world.Shape.Height(world.OriginX + at.x, world.OriginZ + at.z) - 3f) StandOnGround();
        }
    }
}
