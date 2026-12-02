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

        bool drawerOut;
        float slide;                 // 0 shut, 1 out
        Vector3 shutAt;

        public bool DrawerOut => drawerOut;
        public override string Label => "till";
        public override string Prompt => drawerOut ? "shut the till" : "open the till";

        /// <summary>Adds the invisible box to aim at, in a parent's space, and the drawer to slide.</summary>
        public static Register Make(Transform parent, Vector3 centre, Vector3 size, Transform drawer)
        {
            var go = new GameObject("Register");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = centre;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var register = go.AddComponent<Register>();
            register.drawer = drawer;
            return register;
        }

        void Awake()
        {
            if (drawer != null) shutAt = drawer.localPosition;
        }

        protected override void Use()
        {
            drawerOut = !drawerOut;
            if (drawerOut) Notices.Say("The till is empty");
        }

        // Not Update, which the base class uses.
        void LateUpdate()
        {
            if (drawer == null) return;
            float target = drawerOut ? 1f : 0f;
            if (slide == target) return;
            slide = Mathf.MoveTowards(slide, target, Time.deltaTime / slideTime);
            drawer.localPosition = shutAt + Vector3.left * (travel * Mathf.SmoothStep(0f, 1f, slide));
        }
    }
}
