using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// Something you look at and use with the use button: a pump, a toilet, an item to take. Using it "opens" it, and
    /// it shuts again at once while <see cref="Use"/> does the work.
    /// </summary>
    public abstract class Usable : Openable
    {
        public static readonly List<Usable> All = new();

        public override bool IsShut => true;

        Collider box;

        void OnEnable() => All.Add(this);

        void OnDisable() => All.Remove(this);

        public override bool Hit(Ray ray, out float distance)
        {
            distance = 0f;
            if (box == null) box = GetComponent<Collider>();
            if (box == null || !box.Raycast(ray, out var hit, 100f)) return false;
            distance = hit.distance;
            return true;
        }

        void Update()
        {
            if (!IsOpen) return;
            Close();
            Use();
        }

        protected abstract void Use();
    }
}
