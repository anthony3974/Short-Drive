using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// Where something was at one moment, in the world's own numbers rather than the scene's (the scene's middle moves about
    /// as the drive goes on, and differently on each phone). A person and the car both use it; each fills in what it has.
    /// </summary>
    public struct Motion
    {
        public double x, z;
        public float y;
        public Quaternion rotation;
        public Vector3 velocity;
        /// <summary>People: how far the head is tipped up or down.</summary>
        public float pitch;
        /// <summary>The car: how far the front wheels are turned, and how hard the pedal is pressed.</summary>
        public float steer, throttle;

        public static Motion Blend(in Motion a, in Motion b, float t) => new()
        {
            x = a.x + (b.x - a.x) * t,
            z = a.z + (b.z - a.z) * t,
            y = Mathf.Lerp(a.y, b.y, t),
            rotation = Quaternion.Slerp(a.rotation, b.rotation, t),
            velocity = Vector3.Lerp(a.velocity, b.velocity, t),
            pitch = Mathf.LerpAngle(a.pitch, b.pitch, t),
            steer = Mathf.Lerp(a.steer, b.steer, t),
            throttle = Mathf.Lerp(a.throttle, b.throttle, t),
        };

        /// <summary>This scene's position for it, given where the scene's middle is in the world.</summary>
        public Vector3 Position(double originX, double originZ) => new((float)(x - originX), y, (float)(z - originZ));
    }

    /// <summary>
    /// What the other phone has told us about something that moves, played back a moment late so it moves smoothly. The phone
    /// sends about twenty times a second; drawing the latest as it arrives would make the car jump in steps, and the late
    /// ones would make it stutter. Instead the last few are kept, and what's drawn is where it was a tenth of a second ago,
    /// worked out between the two that surround that moment. If the next one is late, it carries on at its last speed for a
    /// little, then waits.
    /// </summary>
    public class Timeline
    {
        struct Entry
        {
            public double At;
            public Motion Motion;
        }

        const int Kept = 40;

        readonly List<Entry> entries = new();
        double offset;
        bool known;

        /// <summary>How far behind the other phone it's drawn, in seconds. More hides a worse connection, and looks later.</summary>
        public float delay = 0.1f;
        /// <summary>The longest, in seconds, that it carries on without news.</summary>
        public float carryOn = 0.25f;

        public int Count => entries.Count;
        /// <summary>The newest thing we were told.</summary>
        public Motion Latest => entries.Count == 0 ? default : entries[^1].Motion;

        public void Clear()
        {
            entries.Clear();
            known = false;
        }

        /// <summary>
        /// Takes in a report. <paramref name="sentAt"/> is the other phone's clock when it sent it, <paramref name="now"/>
        /// ours when it arrived; the two clocks don't agree, but how far apart they look is what counts. The reports that
        /// came quickest say what the real gap is; late ones only nudge it.
        /// </summary>
        public void Add(double sentAt, double now, in Motion motion)
        {
            double apparent = now - sentAt;
            if (!known)
            {
                offset = apparent;
                known = true;
            }
            else if (apparent < offset) offset = apparent;
            else offset += (apparent - offset) * 0.002;

            // Reports can arrive out of order, or twice; an old one is no use.
            if (entries.Count > 0 && sentAt <= entries[^1].At) return;
            entries.Add(new Entry { At = sentAt, Motion = motion });
            if (entries.Count > Kept) entries.RemoveAt(0);
        }

        /// <summary>Where it is now, as far as we can tell. False when nothing has been heard.</summary>
        public bool TryGet(double now, out Motion result)
        {
            if (entries.Count == 0)
            {
                result = default;
                return false;
            }
            double t = now - offset - delay;
            if (t <= entries[0].At)
            {
                result = entries[0].Motion;
                return true;
            }
            for (int i = 1; i < entries.Count; i++)
            {
                if (entries[i].At < t) continue;
                var from = entries[i - 1];
                var to = entries[i];
                result = Motion.Blend(from.Motion, to.Motion, (float)((t - from.At) / (to.At - from.At)));
                return true;
            }

            // Past the newest: on at the speed it was going.
            var last = entries[^1];
            float over = (float)Math.Min(t - last.At, carryOn);
            result = last.Motion;
            result.x += last.Motion.velocity.x * over;
            result.z += last.Motion.velocity.z * over;
            result.y += last.Motion.velocity.y * over;
            return true;
        }
    }
}
