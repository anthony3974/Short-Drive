using UnityEngine;

namespace ShortDrive
{
    /// <summary>A toilet, at home or in a gas station. Look at it and press the use button.</summary>
    public class Toilet : Usable
    {
        public override string Label => "toilet";
        public override string Prompt => "use the toilet";

        /// <summary>Adds an invisible box to aim at, in a parent's space.</summary>
        public static Toilet Make(Transform parent, Vector3 centre, Vector3 size)
        {
            var go = new GameObject("Toilet");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = centre;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            return go.AddComponent<Toilet>();
        }

        protected override void Use()
        {
            var walker = FindFirstObjectByType<Walker>();
            if (walker == null) return;
            Shared.Do(walker, Act.Toilet, 0, 0, 0, answer => Notices.Say(answer.ok ? "That's better" : "You don't need to go"));
        }
    }
}
