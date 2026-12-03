using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ShortDrive
{
    /// <summary>
    /// The other player as the one you see: the cartoon figure (Assets/Player/Resources/StickFigure.fbx, made by
    /// Assets/Player/Models/build_stickman.py), standing in the world or sitting in a seat. It walks and runs at the pace
    /// they move, and its head turns where they look. There is nothing solid about it, so nobody gets stuck on the other.
    /// The object sits at the head, which is where everything else is measured from; the figure hangs under it.
    /// The clips are played straight through a playable graph, so there is no animator controller to keep in step.
    /// </summary>
    public class PersonBody : MonoBehaviour
    {
        /// <summary>How far the head is above the feet, standing.</summary>
        public const float HeadHeight = 1.62f;

        // The figure is 1.3 m tall with its head's centre 1.10 m up, and the Sit poses lower its hips by 0.18 m.
        const float FigureHead = 1.10f;
        const float SitDrop = 0.18f;
        // Standing it is made as tall as a person. In a seat it is smaller, so the hips land near the cushion and the head
        // stays at the eye point under the roof.
        const float StandScale = HeadHeight / FigureHead;
        const float SitScale = 1.2f;

        // How fast the walk and the run carry the figure along at the scale above, in metres a second. A clip is played
        // faster or slower than that to match how fast they really move, so the feet don't skate.
        const float WalkPace = 1.4f;
        const float RunPace = 2.9f;
        const float MaxClipSpeed = 2.4f;
        // Slower than this they are standing; faster than RunFrom they are running.
        const float MovingFrom = 0.15f, WalkingBy = 0.8f, RunFrom = 4f, RunningBy = 5f;

        enum Clip { Idle, Walk, Run, Sit, SitDrive }
        static readonly string[] ClipNames = { "Idle", "Walk", "Run", "Sit", "SitDrive" };

        Transform model, head;
        Material material;
        bool sitting, driving;
        Quaternion look = Quaternion.identity;

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable[] players;
        float[] lengths, phases, weights;

        Vector3 lastFeet;
        float lastStand = float.NegativeInfinity, measured, speed;

        /// <summary>
        /// Makes the body. <paramref name="like"/> is not used any more, since the figure brings its own materials, and is kept
        /// so callers don't change. The figure's body takes <paramref name="colour"/>; its eyes stay white.
        /// </summary>
        public static PersonBody Make(Material like, Color colour)
        {
            var root = new GameObject("Other Player");
            var body = root.AddComponent<PersonBody>();
            body.Build(colour);
            body.Hang(false);
            return body;
        }

        void Build(Color colour)
        {
            var prefab = Resources.Load<GameObject>("StickFigure");
            if (prefab == null)
            {
                Debug.LogError("PersonBody: Resources/StickFigure is missing, so the other player can't be seen.");
                return;
            }
            var figure = Instantiate(prefab, transform);
            figure.name = "Figure";
            model = figure.transform;
            head = Find(model, "Head");

            foreach (var skin in figure.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // The body takes the player's colour and the eyes stay as they are.
                var materials = skin.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !materials[i].name.StartsWith("StickFigure")) continue;
                    material = new Material(materials[i]);
                    material.color = colour;
                    if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", colour);
                    materials[i] = material;
                }
                skin.sharedMaterials = materials;
            }

            var animator = figure.GetComponentInChildren<Animator>();
            if (animator == null) animator = figure.AddComponent<Animator>();
            animator.applyRootMotion = false;
            BuildGraph(animator);
        }

        void BuildGraph(Animator animator)
        {
            var found = Resources.LoadAll<AnimationClip>("StickFigure");
            int count = ClipNames.Length;
            graph = PlayableGraph.Create("Other Player");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            mixer = AnimationMixerPlayable.Create(graph, count);
            players = new AnimationClipPlayable[count];
            lengths = new float[count];
            phases = new float[count];
            weights = new float[count];
            for (int i = 0; i < count; i++)
            {
                AnimationClip clip = null;
                foreach (var c in found)
                    if (c.name == ClipNames[i]) clip = c;
                if (clip == null) Debug.LogError($"PersonBody: the figure has no {ClipNames[i]} clip.");
                players[i] = AnimationClipPlayable.Create(graph, clip);
                // The time is set by hand every frame, so a clip never runs on or stops by itself.
                players[i].SetSpeed(0.0);
                lengths[i] = clip != null ? clip.length : 1f;
                graph.Connect(players[i], 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
            }
            AnimationPlayableOutput.Create(graph, "Figure", animator).SetSourcePlayable(mixer);
            weights[(int)Clip.Idle] = 1f;
            mixer.SetInputWeight((int)Clip.Idle, 1f);
            graph.Play();
        }

        static Transform Find(Transform under, string name)
        {
            foreach (var t in under.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        void OnEnable()
        {
            if (graph.IsValid()) graph.Play();
        }

        void OnDisable()
        {
            if (graph.IsValid()) graph.Stop();
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
            if (material != null) Destroy(material);
        }

        /// <summary>Hangs the figure under the head, at the size it is for standing or sitting.</summary>
        void Hang(bool sit)
        {
            sitting = sit;
            if (model == null) return;
            float scale = sit ? SitScale : StandScale;
            model.localScale = Vector3.one * scale;
            model.localPosition = new Vector3(0f, -(FigureHead - (sit ? SitDrop : 0f)) * scale, 0f);
            model.localRotation = Quaternion.identity;
        }

        /// <summary>The clip showing most right now, for tests and for looking at: Idle, Walk, Run, Sit or SitDrive.</summary>
        public string Doing
        {
            get
            {
                int best = 0;
                for (int i = 1; weights != null && i < weights.Length; i++)
                    if (weights[i] > weights[best]) best = i;
                return ClipNames[best];
            }
        }

        /// <summary>On their feet at a place in the world, turned to a heading, looking up or down.</summary>
        public void Stand(Vector3 feet, float yaw, float pitch)
        {
            if (sitting || transform.parent != null)
            {
                transform.SetParent(null, true);
                Hang(false);
                lastStand = float.NegativeInfinity;
            }

            // How fast they are going, from how far they have moved since the last time; it is zero after a jump (the scene's
            // middle moving, say) or a break.
            float dt = Time.time - lastStand;
            if (dt > 0f && dt < 0.25f)
            {
                var step = feet - lastFeet;
                step.y = 0f;
                float v = step.magnitude / dt;
                measured = v < 15f ? v : 0f;
            }
            else measured = 0f;
            lastFeet = feet;
            lastStand = Time.time;

            transform.SetPositionAndRotation(feet + Vector3.up * HeadHeight, Quaternion.Euler(0f, yaw, 0f));
            look = Quaternion.Euler(pitch, 0f, 0f);
        }

        /// <summary>In a seat of the car: the head at a point in the car's space, looking a way relative to the car.</summary>
        public void SitIn(Transform car, Vector3 headAt, float yaw, float pitch)
        {
            if (!sitting || transform.parent != car)
            {
                transform.SetParent(car, false);
                Hang(true);
            }
            // The car's wheel is on the left, the driver's side (negative x).
            driving = headAt.x < 0f;
            measured = 0f;
            transform.localPosition = headAt;
            transform.localRotation = Quaternion.identity;
            look = Quaternion.Euler(pitch, yaw, 0f);
        }

        void Update()
        {
            if (!graph.IsValid()) return;
            float dt = Time.deltaTime;
            speed = Mathf.Lerp(speed, sitting ? 0f : measured, 1f - Mathf.Exp(-12f * dt));

            // What each clip should show, and how fast it plays.
            float moving = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(MovingFrom, WalkingBy, speed));
            float running = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RunFrom, RunningBy, speed));
            var target = new float[ClipNames.Length];
            if (sitting) target[(int)(driving ? Clip.SitDrive : Clip.Sit)] = 1f;
            else
            {
                target[(int)Clip.Idle] = 1f - moving;
                target[(int)Clip.Walk] = moving * (1f - running);
                target[(int)Clip.Run] = moving * running;
            }

            float sum = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = Mathf.MoveTowards(weights[i], target[i], 6f * dt);
                sum += weights[i];
            }
            for (int i = 0; i < weights.Length; i++)
            {
                mixer.SetInputWeight(i, sum > 0f ? weights[i] / sum : 0f);
                float rate = i == (int)Clip.Walk ? Mathf.Clamp(speed / WalkPace, 0.5f, MaxClipSpeed)
                    : i == (int)Clip.Run ? Mathf.Clamp(speed / RunPace, 0.5f, MaxClipSpeed)
                    : 1f;
                phases[i] = Mathf.Repeat(phases[i] + dt * rate / lengths[i], 1f);
                // The two poses are one frame long, so they hold; the others go round.
                players[i].SetTime(i >= (int)Clip.Sit ? 0.0 : phases[i] * lengths[i]);
            }
        }

        // After the animation has moved the bones, turn the head to where they look.
        void LateUpdate()
        {
            if (head == null) return;
            var turn = transform.rotation * look * Quaternion.Inverse(transform.rotation);
            head.rotation = turn * head.rotation;
        }
    }
}
