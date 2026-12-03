using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// Something small to take: look at it and press the use button, and it's in your hands. Put it in the trunk from
    /// there. Once taken, it stays gone, even when the land round it is unloaded and built again.
    /// </summary>
    public class Pickup : Usable
    {
        // (building number, spot) of everything taken. The home is building 0.
        static readonly HashSet<(long, int)> Taken = new();

        /// <summary>The box that counts as looking at an item, in metres.</summary>
        public static readonly Vector3 AimSize = new(0.4f, 0.4f, 0.4f);

        public ItemKind kind;
        public (long building, int spot) key;
        public Walker carrier;

        public override string Label => kind.Name();
        public override string Prompt => $"take the {kind.Name()}";

        public static void ForgetTaken() => Taken.Clear();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Taken.Clear();

        public static bool IsTaken(long building, int spot) => Taken.Contains((building, spot));

        /// <summary>Takes an item out of the world for good, wherever it's loaded, and tells the other phone if there is one.</summary>
        public static void Take(long building, int spot)
        {
            Remove(building, spot);
            Shared.Tell(new TakenMessage { buildings = new[] { building }, spots = new[] { spot } });
        }

        static void Remove(long building, int spot)
        {
            Taken.Add((building, spot));
            foreach (var thing in new List<Usable>(Usable.All))
                if (thing is Pickup pickup && pickup.key == (building, spot)) Destroy(pickup.gameObject);
        }

        /// <summary>Everything taken so far, for a phone that has just joined.</summary>
        public static TakenMessage AllTaken()
        {
            var message = new TakenMessage { all = true, buildings = new long[Taken.Count], spots = new int[Taken.Count] };
            int i = 0;
            foreach (var (building, spot) in Taken)
            {
                message.buildings[i] = building;
                message.spots[i++] = spot;
            }
            return message;
        }

        /// <summary>The host says what has been taken: all of it, replacing what this phone thought, or the newest.</summary>
        public static void Heard(TakenMessage message)
        {
            if (message.all) Taken.Clear();
            for (int i = 0; message.buildings != null && i < message.buildings.Length; i++)
                Remove(message.buildings[i], message.spots[i]);
        }

        /// <summary>Puts an item with its base at a place in a parent's space, unless it was taken already.</summary>
        public static Pickup Make(Transform parent, Vector3 at, ItemKind kind, long building, int spot,
            TileBuilder.Materials m)
        {
            if (Taken.Contains((building, spot))) return null;
            bool food = kind == ItemKind.Food;
            var item = new GameObject(kind.Name());
            item.transform.SetParent(parent, false);
            // A few millimetres up, so the glass base doesn't lie in the same plane as the shelf it stands on.
            item.transform.localPosition = at + Vector3.up * 0.003f;
            // Food is a tin, a box or a jar of something, by spot; water is a bottle with a cap and a label.
            if (!food)
            {
                // No two pieces share a top or a bottom, or they'd fight over the same pixels.
                Cyl(item, 0f, 0.17f, 0.04f, m.glass);                   // bottle
                Cyl(item, 0.01f, 0.1f, 0.035f, m.tile);                 // water
                Cyl(item, 0.17f, 0.05f, 0.017f, m.glass);               // neck
                Cyl(item, 0.22f, 0.04f, 0.021f, m.white);               // cap
                Cyl(item, 0.04f, 0.05f, 0.0415f, m.white);              // label
            }
            else if (spot % 3 == 0)
            {
                Cyl(item, 0f, 0.11f, 0.04f, m.steel);                   // tin
                Cyl(item, 0.025f, 0.06f, 0.0415f, m.roof);              // label
                Cyl(item, 0.105f, 0.008f, 0.043f, m.concrete);          // rim
            }
            else if (spot % 3 == 2)
            {
                Cyl(item, 0f, 0.13f, 0.042f, m.glass);                  // jar
                Cyl(item, 0.01f, 0.1f, 0.037f, m.wall);                 // what's in it
                Cyl(item, 0.13f, 0.025f, 0.044f, m.roof);               // lid
                Cyl(item, 0.03f, 0.05f, 0.0435f, m.white);              // label
            }
            else
            {
                Slab(item, 0f, new Vector3(0.1f, 0.2f, 0.12f), m.wood); // box
                Slab(item, 0.07f, new Vector3(0.104f, 0.07f, 0.124f), m.roof);
                Slab(item, 0.2f, new Vector3(0.11f, 0.012f, 0.13f), m.white);
            }
            // A little bigger box than the item, to be easy to aim at, that nobody bumps into. It has to stay small: shop
            // shelf items are 0.3 m apart, and a wide box would be picked while looking at the car's door or trunk.
            var aim = item.AddComponent<BoxCollider>();
            aim.isTrigger = true;
            aim.center = Vector3.up * 0.1f;
            aim.size = AimSize;
            var pickup = item.AddComponent<Pickup>();
            pickup.kind = kind;
            pickup.key = (building, spot);
            return pickup;
        }

        // A round piece standing from 'bottom' metres up, 'height' tall.
        static void Cyl(GameObject item, float bottom, float height, float radius, Material material)
        {
            var part = Piece(item, PrimitiveType.Cylinder, material);
            part.transform.localPosition = Vector3.up * (bottom + height / 2f);
            part.transform.localScale = new Vector3(radius * 2f, height / 2f, radius * 2f);
        }

        // A box piece standing from 'bottom' metres up, of the given size.
        static void Slab(GameObject item, float bottom, Vector3 size, Material material)
        {
            var part = Piece(item, PrimitiveType.Cube, material);
            part.transform.localPosition = Vector3.up * (bottom + size.y / 2f);
            part.transform.localScale = size;
        }

        static GameObject Piece(GameObject item, PrimitiveType shape, Material material)
        {
            var part = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(item.transform, false);
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            TileBuilder.SeeThrough(part.GetComponent<MeshRenderer>());
            return part;
        }

        protected override void Use()
        {
            var walker = carrier != null ? carrier : FindFirstObjectByType<Walker>();
            if (walker != null) Shared.Take(walker, this);
        }
    }
}
