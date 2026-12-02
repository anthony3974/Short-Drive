using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// The car's windows are tinted, which from outside looks right but from the driver's seat lays a grey haze over the
    /// whole road. In the driver's view the glass is swapped for a clear copy, so you look straight through.
    /// </summary>
    public class CarGlass : MonoBehaviour
    {
        const string GlassName = "CarGlass";

        struct Slot
        {
            public Renderer Renderer;
            public int Index;
            public Material Tinted;
        }

        readonly List<Slot> slots = new();
        Material clear;
        bool isClear;

        /// <summary>Whether the windows are fully see-through.</summary>
        public bool Clear
        {
            get => isClear;
            set
            {
                if (value == isClear) return;
                isClear = value;
                foreach (var slot in slots)
                {
                    var materials = slot.Renderer.sharedMaterials;
                    materials[slot.Index] = value ? clear : slot.Tinted;
                    slot.Renderer.sharedMaterials = materials;
                }
            }
        }

        void Awake()
        {
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !materials[i].name.StartsWith(GlassName)) continue;
                    if (clear == null)
                    {
                        // The same glass with nothing in it: no tint, no shine.
                        clear = new Material(materials[i]) { name = GlassName + " (clear)" };
                        var colour = clear.GetColor("_BaseColor");
                        colour.a = 0f;
                        clear.SetColor("_BaseColor", colour);
                    }
                    slots.Add(new Slot { Renderer = renderer, Index = i, Tinted = materials[i] });
                }
            }
        }

        void OnDestroy()
        {
            if (clear != null) Destroy(clear);
        }
    }
}
