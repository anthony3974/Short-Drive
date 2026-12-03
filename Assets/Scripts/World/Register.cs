using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// The cash register on a shop or gas station counter. Look at it and press the use button, and the cash drawer slides
    /// out; press again and it slides shut. The place was left a long time ago, so the drawer is empty.
    /// </summary>
    public class Register : Usable
    {
        /// <summary>The part that slides, in the building's space.</summary>
        public Transform drawer;
        [Tooltip("How far the drawer comes out, in metres, along the building's -X (toward the road).")]
        public float travel = 0.3f;
        [Tooltip("Seconds to slide all the way.")]
        public float slideTime = 0.25f;

        /// <summary>The tills that are open, by the number of their building. They stay as they were left.</summary>
        public static readonly System.Collections.Generic.HashSet<long> Out = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Out.Clear();

        /// <summary>Opens a till that's shut and shuts one that's open. True if it's open now.</summary>
        public static bool Toggle(long building)
        {
            if (Out.Remove(building)) return false;
            Out.Add(building);
            return true;
        }

        /// <summary>Takes the host's word for which tills are open.</summary>
        public static void Replace(long[] open)
        {
            Out.Clear();
            if (open != null) foreach (var building in open) Out.Add(building);
        }

        /// <summary>The building it is in.</summary>
        public long building;
        float slide;                 // 0 shut, 1 out
        Vector3 shutAt;

        public bool DrawerOut => Out.Contains(building);
        public override string Label => "till";
        public override string Prompt => DrawerOut ? "shut the till" : "open the till";

        /// <summary>Adds the invisible box to aim at, in a parent's space, and the drawer to slide.</summary>
        public static Register Make(Transform parent, Vector3 centre, Vector3 size, Transform drawer, long building = 0)
        {
            var go = new GameObject("Register");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = centre;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var register = go.AddComponent<Register>();
            register.drawer = drawer;
            register.building = building;
            return register;
        }

        void Awake()
        {
            if (drawer == null) return;
            shutAt = drawer.localPosition;
            // Built again with its drawer left open: it's out already.
            if (DrawerOut)
            {
                slide = 1f;
                drawer.localPosition = shutAt + Vector3.left * travel;
            }
        }

        protected override void Use() =>
            Shared.Do(FindFirstObjectByType<Walker>(), Act.Drawer, building, 0, 0, answer =>
            {
                if (answer.amount > 0f) Notices.Say("The till is empty");
            });

        // Not Update, which the base class uses.
        void LateUpdate()
        {
            if (drawer == null) return;
            float target = DrawerOut ? 1f : 0f;
            if (slide == target) return;
            slide = Mathf.MoveTowards(slide, target, Time.deltaTime / slideTime);
            drawer.localPosition = shutAt + Vector3.left * (travel * Mathf.SmoothStep(0f, 1f, slide));
        }
    }
}
