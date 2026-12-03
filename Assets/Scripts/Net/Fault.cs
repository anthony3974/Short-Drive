using System.Collections;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// A bad connection made on purpose, for testing: some of what a phone sends is lost, and the rest is held back a little, by
    /// a different amount each time (so some arrives out of order, as it can on a hotspot in a moving car).
    /// </summary>
    public class Fault
    {
        public float drop, lagMs, jitterMs;
        readonly System.Random random = new(11);

        /// <summary>From "0.15,40,80": a share lost, a delay, and how much more it may vary.</summary>
        public static Fault Parse(string text)
        {
            var part = text.Split(',');
            float Number(int i) => i < part.Length && float.TryParse(part[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0f;
            return new Fault { drop = Number(0), lagMs = Number(1), jitterMs = Number(2) };
        }

        /// <summary>How long to hold something before sending it, or null if it is lost.</summary>
        public float? Hold()
        {
            if (random.NextDouble() < drop) return null;
            return (lagMs + (float)random.NextDouble() * jitterMs) / 1000f;
        }
    }
}
