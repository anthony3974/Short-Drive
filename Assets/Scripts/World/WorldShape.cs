using System;

namespace ShortDrive
{
    /// <summary>
    /// The world as pure functions of world position (metres, double): where the road goes, how high the ground is and
    /// where the buildings stand. Tiles are built from this, so they always meet, and driving back shows the same land.
    /// The road runs on forever toward +Z, one X for every Z.
    /// </summary>
    public class WorldShape
    {
        /// <summary>How far a building's middle is from the road's middle.</summary>
        public const float BuildingOffset = 19f;
        /// <summary>Level ground round a building, then this much more to blend into the land.</summary>
        public const float PadRadius = 14f, PadBlend = 22f;

        public enum BuildingKind { Home, Plain, GasStation, Shop }

        /// <summary>Buildings come in groups of this many, and each group has exactly one gas station.</summary>
        public const int GroupSize = 3;

        public readonly struct Building
        {
            public readonly long Index;
            public readonly double X, Z;
            public readonly int Side;       // -1 left of the road, 1 right
            public readonly BuildingKind Kind;

            public Building(long index, double x, double z, int side, BuildingKind kind)
            {
                Kind = kind;
                Index = index;
                X = x;
                Z = z;
                Side = side;
            }
        }

        // Always at road height this far past the road's edge (more than one ground grid cell).
        const float Shoulder = 4f, ShoulderBlend = 5f;

        readonly WorldSettings s;

        public WorldShape(WorldSettings settings) => s = settings;

        public float HalfRoad => s.roadWidth * 0.5f;

        // 0 on the straight start, easing to 1.
        float Ease(double z) => Smooth((float)((Math.Abs(z) - s.straightStart) / 200.0));

        public double RoadX(double z)
        {
            double u = z / s.curveLength;
            return Ease(z) * s.curveAmount *
                   (Noise.At(s.seed + 11, u) + 0.35f * Noise.At(s.seed + 12, u * 2.3));
        }

        /// <summary>The road's sideways metres per metre of Z.</summary>
        public double RoadSlope(double z) => (RoadX(z + 0.5) - RoadX(z - 0.5));

        public float RoadHeight(double z)
        {
            double u = z / s.riseLength;
            return Ease(z) * s.roadRise * (Noise.At(s.seed + 21, u) + 0.3f * Noise.At(s.seed + 22, u * 2.7));
        }

        /// <summary>Distance from the road's middle line, in metres.</summary>
        public float RoadDistance(double x, double z)
        {
            double slope = RoadSlope(z);
            return (float)(Math.Abs(x - RoadX(z)) / Math.Sqrt(1.0 + slope * slope));
        }

        /// <summary>The building nearest this Z. Building 0 is home, beside the start.</summary>
        public Building BuildingNear(double z)
        {
            long k = (long)Math.Floor(z / s.buildingSpacing + 0.5);
            return BuildingAt(k);
        }

        public Building BuildingAt(long k)
        {
            uint h = Noise.Hash(s.seed + 31, k);
            double jitter = k == 0 ? 0.0 : ((h & 1023) / 1023.0 - 0.5) * 0.4 * s.buildingSpacing;
            double z = k == 0 ? 12.0 : k * (double)s.buildingSpacing + jitter;
            int side = k == 0 || (h & 1024) != 0 ? 1 : -1;
            double slope = RoadSlope(z);
            double x = RoadX(z) + side * BuildingOffset * Math.Sqrt(1.0 + slope * slope);
            return new Building(k, x, z, side, KindOf(k));
        }

        /// <summary>
        /// One building in every group is a gas station, so there is always one within a few buildings. The home is
        /// never one, and stands in the first group, which therefore has its station in one of the other two spots.
        /// </summary>
        public BuildingKind KindOf(long k)
        {
            if (k == 0) return BuildingKind.Home;
            long group = (long)Math.Floor(k / (double)GroupSize);
            int spot = (int)(k - group * GroupSize);
            int station = (int)(Noise.Hash(s.seed + 71, group) % GroupSize);
            if (group == 0 && station == 0) station = 1 + (int)(Noise.Hash(s.seed + 72, group) % (GroupSize - 1));
            if (spot == station) return BuildingKind.GasStation;
            // Roughly two in five of the rest are shops, with a little food and water left inside.
            return Noise.Hash(s.seed + 73, k) % 5 < 2 ? BuildingKind.Shop : BuildingKind.Plain;
        }

        public float Height(double x, double z)
        {
            float ground = RoadHeight(z);
            float distance = RoadDistance(x, z);
            float flat = HalfRoad + Math.Max(4f, s.verge);
            float wild = Smooth((distance - flat) / s.blend);

            // Level ground round the nearest building, leaving the road and its shoulders at the road's own height.
            var b = BuildingNear(z);
            double dx = x - b.X, dz = z - b.Z;
            float pad = Smooth(((float)Math.Sqrt(dx * dx + dz * dz) - PadRadius) / PadBlend);
            if (pad < 1f)
            {
                float level = (1f - pad) * Smooth((distance - HalfRoad - Shoulder) / ShoulderBlend);
                ground += (RoadHeight(b.Z) - ground) * level;
                wild *= pad;
            }
            if (wild <= 0f) return ground;

            double u = x / s.hillSize, v = z / s.hillSize;
            float hills = Noise.At(s.seed + 41, u, v) + 0.4f * Noise.At(s.seed + 42, u * 2.1, v * 2.1) +
                          0.15f * Noise.At(s.seed + 43, u * 4.7, v * 4.7);
            float bumps = Noise.At(s.seed + 44, x / s.bumpSize, z / s.bumpSize);
            return ground + wild * (s.hillHeight * hills + s.bumpHeight * bumps);
        }

        static float Smooth(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }
    }
}
