using System;

namespace ShortDrive
{
    /// <summary>
    /// Seeded smooth noise in double precision, so the world never repeats and stays exact however far the car goes
    /// (Mathf.PerlinNoise repeats every 256 units and loses detail at large floats). Results are in -1 to 1.
    /// </summary>
    public static class Noise
    {
        public static uint Hash(int seed, long x, long y = 0)
        {
            unchecked
            {
                ulong h = (ulong)seed * 0x9E3779B97F4A7C15UL;
                h = (h ^ (ulong)x) * 0xBF58476D1CE4E5B9UL;
                h = (h ^ (h >> 31) ^ (ulong)y) * 0x94D049BB133111EBUL;
                return (uint)(h ^ (h >> 32));
            }
        }

        static double Value(int seed, long x, long y) => Hash(seed, x, y) / (double)uint.MaxValue * 2.0 - 1.0;

        static double Fade(double t) => t * t * t * (t * (t * 6.0 - 15.0) + 10.0);

        public static float At(int seed, double x)
        {
            long x0 = (long)Math.Floor(x);
            double a = Value(seed, x0, 0), b = Value(seed, x0 + 1, 0);
            return (float)(a + (b - a) * Fade(x - x0));
        }

        public static float At(int seed, double x, double y)
        {
            long x0 = (long)Math.Floor(x), y0 = (long)Math.Floor(y);
            double tx = Fade(x - x0), ty = Fade(y - y0);
            double a = Value(seed, x0, y0), b = Value(seed, x0 + 1, y0);
            double c = Value(seed, x0, y0 + 1), d = Value(seed, x0 + 1, y0 + 1);
            double near = a + (b - a) * tx, far = c + (d - c) * tx;
            return (float)(near + (far - near) * ty);
        }
    }
}
