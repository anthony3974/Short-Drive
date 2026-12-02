using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// The other player as the one you see: a plain body with a head that turns, standing in the world or sitting in a seat.
    /// There is nothing solid about it, so nobody gets stuck on the other. The object sits at the head, which is where
    /// everything else is measured from.
    /// </summary>
    public class PersonBody : MonoBehaviour
    {
        /// <summary>How far the head is above the feet, standing.</summary>
        public const float HeadHeight = 1.62f;

        Transform head, torso;
        Material material;
        bool sitting;

        public static PersonBody Make(Material like, Color colour)
        {
            var root = new GameObject("Other Player");
            var body = root.AddComponent<PersonBody>();
            body.material = new Material(like) { color = colour };
            if (body.material.HasProperty("_BaseColor")) body.material.SetColor("_BaseColor", colour);

            var headObject = new GameObject("Head");
            headObject.transform.SetParent(root.transform, false);
            body.head = headObject.transform;
            Part(headObject.transform, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.24f, 0.28f, 0.26f), body.material);
            // A nose, so it can be seen which way they look.
            Part(headObject.transform, PrimitiveType.Cube, new Vector3(0f, -0.02f, 0.14f), new Vector3(0.05f, 0.07f, 0.1f),
                body.material);

            body.torso = Part(root.transform, PrimitiveType.Capsule, Vector3.zero, Vector3.one, body.material);
            body.Sit(false);
            return body;
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 at, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(type);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = at;
            part.transform.localScale = scale;
            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return part.transform;
        }

        void OnDestroy()
        {
            if (material != null) Destroy(material);
        }

        /// <summary>Shorter when sitting: the legs are folded and the body doesn't reach the floor.</summary>
        void Sit(bool sit)
        {
            sitting = sit;
            torso.localPosition = new Vector3(0f, sit ? -0.4f : -HeadHeight / 2f - 0.05f, 0f);
            torso.localScale = new Vector3(0.5f, sit ? 0.32f : 0.7f, 0.42f);
        }

        /// <summary>On their feet at a place in the world, turned to a heading, looking up or down.</summary>
        public void Stand(Vector3 feet, float yaw, float pitch)
        {
            if (sitting || transform.parent != null)
            {
                transform.SetParent(null, true);
                Sit(false);
            }
            transform.SetPositionAndRotation(feet + Vector3.up * HeadHeight, Quaternion.Euler(0f, yaw, 0f));
            head.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        /// <summary>In a seat of the car: the head at a point in the car's space, looking a way relative to the car.</summary>
        public void SitIn(Transform car, Vector3 headAt, float yaw, float pitch)
        {
            if (!sitting || transform.parent != car)
            {
                transform.SetParent(car, false);
                Sit(true);
            }
            transform.localPosition = headAt;
            transform.localRotation = Quaternion.identity;
            head.localRotation = Quaternion.Euler(pitch, yaw, 0f);
        }
    }
}
