using System;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// A short fingerprint of a world, to check two phones built the same one: it comes out the same for the same seed, and
    /// almost surely differs for another.
    /// </summary>
    public static class WorldDigest
    {
        /// <summary>The road, the land and the buildings as the seed makes them, sampled along the first few kilometres.</summary>
        public static string Of(WorldShape shape)
        {
            ulong hash = 14695981039346656037UL;
            void Mix(double value)
            {
                unchecked
                {
                    hash = (hash ^ (ulong)(long)Math.Round(value * 1000.0)) * 1099511628211UL;
                }
            }

            for (double z = -200; z <= 4000; z += 50)
            {
                Mix(shape.RoadX(z));
                Mix(shape.RoadHeight(z));
                for (double x = -60; x <= 60; x += 30) Mix(shape.Height(shape.RoadX(z) + x, z));
            }
            for (long k = -4; k <= 40; k++)
            {
                var b = shape.BuildingAt(k);
                Mix(b.X);
                Mix(b.Z);
                Mix(b.Side);
                Mix((int)b.Kind);
            }
            return hash.ToString("x16");
        }

        /// <summary>How much was actually built under the streamer: the number of meshes and of vertices in them.</summary>
        public static string Built(WorldStreamer world)
        {
            int meshes = 0;
            long vertices = 0;
            foreach (var filter in world.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                meshes++;
                vertices += filter.sharedMesh.vertexCount;
            }
            return $"{meshes} meshes, {vertices} vertices";
        }
    }
}
