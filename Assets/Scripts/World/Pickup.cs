using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// Something small to take: look at it and press the use button, and it's in your hands. Put it in the trunk from
    /// there. Once taken, it stays gone, even when the land round it is unloaded and built again.
    /// </summary>
    public class Pickup : Openable
    {
        public static readonly List<Pickup> All = new();
        // (building number, spot) of everything taken. The home is building 0.
        static readonly HashSet<(long, int)> Taken = new();

        public ItemKind kind;
        public (long building, int spot) key;
        public Walker carrier;

        public override bool IsShut => true;
        public override string Label => kind.Name();
        public override string Prompt => $"take the {kind.Name()}";

        Collider box;

        void OnEnable() => All.Add(this);

        void OnDisable() => All.Remove(this);

        public static void ForgetTaken() => Taken.Clear();

        /// <summary>Puts an item with its base at a place in a parent's space, unless it was taken already.</summary>
        public static Pickup Make(Transform parent, Vector3 at, ItemKind kind, long building, int spot,
            TileBuilder.Materials m)
        {
            if (Taken.Contains((building, spot))) return null;
            bool food = kind == ItemKind.Food;
            var height = food ? 0.1f : 0.22f;
            var item = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            item.name = kind.Name();
            Object.DestroyImmediate(item.GetComponent<Collider>());
            item.transform.SetParent(parent, false);
            item.transform.localPosition = at + Vector3.up * (height / 2f);
            item.transform.localScale = new Vector3(food ? 0.09f : 0.07f, height / 2f, food ? 0.09f : 0.07f);
            item.GetComponent<MeshRenderer>().sharedMaterial = food ? m.roof : m.tile;
            // A bigger box than the item, to be easy to aim at, that nobody bumps into.
            var aim = item.AddComponent<BoxCollider>();
            aim.isTrigger = true;
            aim.size = new Vector3(3f, 1.6f, 3f);
            var pickup = item.AddComponent<Pickup>();
            pickup.kind = kind;
            pickup.key = (building, spot);
            return pickup;
        }

        public override bool Hit(Ray ray, out float distance)
        {
            distance = 0f;
            if (box == null) box = GetComponent<Collider>();
            if (box == null || !box.Raycast(ray, out var hit, 100f)) return false;
            distance = hit.distance;
            return true;
        }

        // Pressing use "opens" the item, which takes it at once.
        void Update()
        {
            if (!IsOpen) return;
            Close();
            var walker = carrier != null ? carrier : FindFirstObjectByType<Walker>();
            if (walker == null || !walker.TakeInHand(kind)) return;
            Taken.Add(key);
            Destroy(gameObject);
        }
    }
}
