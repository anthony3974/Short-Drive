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

        public ItemKind kind;
        public (long building, int spot) key;
        public Walker carrier;

        public override string Label => kind.Name();
        public override string Prompt => $"take the {kind.Name()}";

        public static void ForgetTaken() => Taken.Clear();

        /// <summary>Puts an item with its base at a place in a parent's space, unless it was taken already.</summary>
        public static Pickup Make(Transform parent, Vector3 at, ItemKind kind, long building, int spot,
            TileBuilder.Materials m)
        {
            if (Taken.Contains((building, spot))) return null;
            bool food = kind == ItemKind.Food;
            var item = new GameObject(kind.Name());
            item.transform.SetParent(parent, false);
            item.transform.localPosition = at;
            // Food is a tin or a box of something, by spot; water is a bottle with a cap and a label.
            if (!food)
            {
                Cyl(item, 0f, 0.17f, 0.04f, m.glass);                   // bottle
                Cyl(item, 0.01f, 0.1f, 0.0415f, m.tile);                // water
                Cyl(item, 0.17f, 0.05f, 0.017f, m.glass);               // neck
                Cyl(item, 0.22f, 0.04f, 0.021f, m.white);               // cap
                Cyl(item, 0.06f, 0.05f, 0.043f, m.white);               // label
            }
            else if (spot % 2 == 0)
            {
                Cyl(item, 0f, 0.11f, 0.04f, m.steel);                   // tin
                Cyl(item, 0.025f, 0.06f, 0.0415f, m.roof);              // label
                Cyl(item, 0.105f, 0.008f, 0.043f, m.concrete);          // rim
            }
            else
            {
                Slab(item, 0f, new Vector3(0.1f, 0.2f, 0.12f), m.wood); // box
                Slab(item, 0.07f, new Vector3(0.104f, 0.07f, 0.124f), m.roof);
                Slab(item, 0.2f, new Vector3(0.11f, 0.012f, 0.13f), m.white);
            }
            // A bigger box than the item, to be easy to aim at, that nobody bumps into.
            var aim = item.AddComponent<BoxCollider>();
            aim.isTrigger = true;
            aim.center = Vector3.up * 0.1f;
            aim.size = new Vector3(3f, 1.6f, 3f);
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
            return part;
        }

        protected override void Use()
        {
            var walker = carrier != null ? carrier : FindFirstObjectByType<Walker>();
            if (walker == null || !walker.TakeInHand(kind)) return;
            Taken.Add(key);
            Destroy(gameObject);
        }
    }
}
