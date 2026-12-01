using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShortDrive
{
    /// <summary>
    /// A plain building beside the road that you can walk into: four walls with an open doorway and a few windows, a
    /// floor, a flat roof and sometimes a porch roof. Size, colours, door and windows are drawn from the building's own random
    /// stream, so driving back shows the same building. Everything is boxes, in a space where -X faces the road.
    /// </summary>
    public static class RoadsideBuilding
    {
        const float Thick = 0.24f, Floor = 0.04f;
        const float DoorWidth = 1.3f, DoorHeight = 2.25f;

        // An opening in a wall, in metres along it and up from the floor.
        readonly struct Hole
        {
            public readonly float From, To, Bottom, Top;
            public readonly bool Glass;

            public Hole(float from, float to, float bottom, float top, bool glass)
            {
                From = from;
                To = to;
                Bottom = bottom;
                Top = top;
                Glass = glass;
            }
        }

        public static void Build(Transform root, System.Random random, TileBuilder.Materials m,
            WorldShape.BuildingKind kind, long index)
        {
            bool gasStation = kind == WorldShape.BuildingKind.GasStation, shop = kind == WorldShape.BuildingKind.Shop;
            // A gas station's shop is small, to leave room in front of it for the pumps.
            float width = gasStation ? Range(random, 7f, 10f) : shop ? Range(random, 8f, 12f) : Range(random, 6f, 14f);   // along the road
            float depth = gasStation ? Range(random, 5f, 6.5f) : shop ? Range(random, 6f, 8f) : Range(random, 5f, 10f);  // away from it
            float height = Range(random, 2.8f, 3.6f);

            var outside = Pick(random, m.wall, m.wall, m.plaster, m.concrete, m.trim);
            var roof = Pick(random, m.roof, m.steel, m.dark, m.concrete);

            // Floor, sticking out a little so the door has a step.
            Cube(root, "Floor", -depth / 2f - 0.5f, depth / 2f, -0.3f, Floor, -width / 2f, width / 2f, m.concrete, true);

            // The road-side wall has the doorway, away from the middle by up to a third of the width.
            float doorAt = Range(random, -width / 3f, width / 3f);
            var front = new List<Hole> { new(doorAt - DoorWidth / 2f, doorAt + DoorWidth / 2f, 0f, DoorHeight, false) };
            AddWindows(random, front, width, doorAt - DoorWidth / 2f - 0.6f, doorAt + DoorWidth / 2f + 0.6f, 2);
            var left = new List<Hole>();
            var right = new List<Hole>();
            var back = new List<Hole>();
            AddWindows(random, left, depth - 2f * Thick, 0f, 0f, 2);
            AddWindows(random, right, depth - 2f * Thick, 0f, 0f, 2);
            AddWindows(random, back, width, 0f, 0f, 2);

            Wall(root, "Front", false, -depth / 2f, -width / 2f, width / 2f, height, front, outside, m);
            Wall(root, "Back", false, depth / 2f - Thick, -width / 2f, width / 2f, height, back, outside, m);
            Wall(root, "Left", true, -width / 2f, -depth / 2f + Thick, depth / 2f - Thick, height, left, outside, m);
            Wall(root, "Right", true, width / 2f - Thick, -depth / 2f + Thick, depth / 2f - Thick, height, right, outside, m);

            // The ceiling glows a little, as in the house, since only dim light from the ground reaches it.
            Cube(root, "Ceiling", -depth / 2f, depth / 2f, height - 0.1f, height, -width / 2f, width / 2f, m.ceiling,
                false);
            Cube(root, "Roof", -depth / 2f - 0.4f, depth / 2f + 0.4f, height, height + 0.3f, -width / 2f - 0.4f,
                width / 2f + 0.4f, roof, true);

            if (gasStation)
            {
                Pumps(root, m, roof);
                // A toilet in the back corner, for stopping at.
                Cube(root, "Toilet", depth / 2f - Thick - 0.7f, depth / 2f - Thick - 0.3f, 0f, 0.4f, width / 2f - Thick - 0.9f,
                    width / 2f - Thick - 0.3f, m.white, true);
                Toilet.Make(root, new Vector3(depth / 2f - Thick - 0.6f, 0.4f, width / 2f - Thick - 0.6f),
                    new Vector3(1.2f, 1f, 1.4f));
                return;
            }
            if (shop) Shelves(root, random, m, width, depth, index);

            // Sometimes a porch roof over the door, held up by two posts.
            if (random.NextDouble() < 0.5)
            {
                float reach = Range(random, 1.8f, 2.8f), span = DoorWidth + 1.6f;
                float z0 = Mathf.Clamp(doorAt - span / 2f, -width / 2f, width / 2f - span);
                float x0 = -depth / 2f - reach;
                Cube(root, "Porch roof", x0, -depth / 2f, height - 0.35f, height - 0.1f, z0, z0 + span, roof, false);
                foreach (float z in new[] { z0 + 0.1f, z0 + span - 0.1f })
                    Cube(root, "Post", x0, x0 + 0.15f, 0f, height - 0.35f, z - 0.075f, z + 0.075f, m.trim, true);
            }
        }

        // Left empty and dusty: shelves along the far wall and a counter, with a few tins and bottles still on them.
        static void Shelves(Transform root, System.Random random, TileBuilder.Materials m, float width, float depth,
            long index)
        {
            float back = depth / 2f - Thick, front = back - 0.5f, from = -width / 2f + Thick + 0.4f, to = width / 2f - Thick - 0.4f;
            foreach (float z in new[] { from, to - 0.05f })
                Cube(root, "Shelf post", front, back, 0f, 2f, z, z + 0.05f, m.steel, true);
            int spots = Mathf.FloorToInt((to - from) / 0.5f);
            float[] boards = { 0.4f, 0.95f, 1.5f };
            for (int b = 0; b < boards.Length; b++)
            {
                Cube(root, "Shelf", front, back, boards[b], boards[b] + 0.04f, from, to, m.wood, true);
                for (int i = 0; i < spots; i++)
                {
                    // Every spot draws from the stream whether or not it holds anything, so the rest don't move.
                    bool has = random.NextDouble() < 0.22;
                    var kind = random.NextDouble() < 0.6 ? ItemKind.Food : ItemKind.Water;
                    float z = from + (i + 0.5f) * (to - from) / spots;
                    if (has)
                        Pickup.Make(root, new Vector3((front + back) / 2f, boards[b] + 0.04f, z), kind, index,
                            b * 100 + i, m);
                }
            }
            // A counter by the door side, an empty till on top.
            Cube(root, "Counter", -depth / 2f + 1.2f, -depth / 2f + 2.0f, 0f, 1f, -1.5f, 1.5f, m.wood, true);
            Cube(root, "Till", -depth / 2f + 1.4f, -depth / 2f + 1.8f, 1f, 1.2f, -0.3f, 0.3f, m.dark, false);
        }

        // A flat roof on four posts in front of the shop, with a pump on each side of its middle.
        static void Pumps(Transform root, TileBuilder.Materials m, Material roof)
        {
            const float x0 = -12f, x1 = -6.5f, half = 4.5f, top = 4.4f;
            Cube(root, "Canopy", x0 - 0.3f, x1 + 0.3f, top, top + 0.35f, -half - 0.3f, half + 0.3f, roof, false);
            Cube(root, "Canopy trim", x0 - 0.3f, x1 + 0.3f, top - 0.2f, top, -half - 0.3f, half + 0.3f, m.trim, false);
            Cube(root, "Forecourt", x0 - 0.3f, x1 + 0.3f, -0.3f, Floor, -half - 0.3f, half + 0.3f, m.concrete, true);
            foreach (float x in new[] { x0, x1 - 0.3f })
            foreach (float z in new[] { -half, half - 0.3f })
                Cube(root, "Post", x, x + 0.3f, 0f, top, z, z + 0.3f, m.steel, true);

            foreach (float z in new[] { -2f, 2f })
            {
                var pump = TileBuilder.Box(root, "Pump", new Vector3((x0 + x1) / 2f, 0.85f, z), new Vector3(0.6f, 1.7f, 1.0f),
                    m.white, true);
                pump.AddComponent<FuelPump>();
                TileBuilder.Box(root, "Pump screen", new Vector3((x0 + x1) / 2f, 1.35f, z), new Vector3(0.62f, 0.3f, 0.7f),
                    m.dark, false);
            }
        }

        static void AddWindows(System.Random random, List<Hole> holes, float length, float avoidFrom, float avoidTo,
            int most)
        {
            int count = random.Next(most + 1);
            for (int i = 0; i < count; i++)
            {
                float size = Range(random, 0.9f, 1.5f);
                float at = Range(random, -length / 2f + 0.6f + size / 2f, length / 2f - 0.6f - size / 2f);
                float bottom = Range(random, 0.8f, 1.1f);
                var hole = new Hole(at - size / 2f, at + size / 2f, bottom, bottom + Range(random, 0.9f, 1.2f), true);
                bool clash = hole.To > avoidFrom && hole.From < avoidTo && avoidTo > avoidFrom;
                foreach (var other in holes) clash |= hole.To + 0.4f > other.From && hole.From - 0.4f < other.To;
                if (!clash) holes.Add(hole);
            }
        }

        // A wall made of pieces round its openings. 'runsAlongX' is for the two long sides; the road-side and far walls
        // run along Z. 'fixedAt' is the wall's near face on the other axis; openings are measured from the middle.
        static void Wall(Transform root, string name, bool runsAlongX, float fixedAt, float from, float to,
            float height, List<Hole> holes, Material material, TileBuilder.Materials m)
        {
            holes.Sort((a, b) => a.From.CompareTo(b.From));
            float cursor = from;

            void Piece(float a, float b, float bottom, float top, bool glass)
            {
                if (b - a < 0.01f || top - bottom < 0.01f) return;
                // Glass is a thin pane in the middle of the wall's thickness, and isn't solid.
                float thick = glass ? 0.04f : Thick, at = fixedAt + (Thick - thick) / 2f;
                var mat = glass ? m.glass : material;
                if (runsAlongX) Cube(root, name, a, b, bottom, top, at, at + thick, mat, !glass);
                else Cube(root, name, at, at + thick, bottom, top, a, b, mat, !glass);
            }

            foreach (var h in holes)
            {
                Piece(cursor, h.From, 0f, height, false);
                Piece(h.From, h.To, 0f, h.Bottom, false);
                Piece(h.From, h.To, h.Top, height, false);
                if (h.Glass) Piece(h.From, h.To, h.Bottom, h.Top, true);
                cursor = h.To;
            }
            Piece(cursor, to, 0f, height, false);
        }

        static void Cube(Transform root, string name, float x0, float x1, float y0, float y1, float z0, float z1,
            Material material, bool solid)
        {
            var cube = TileBuilder.Box(root, name, new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f),
                new Vector3(x1 - x0, y1 - y0, z1 - z0), material, solid);
            if (material.renderQueue >= (int)RenderQueue.Transparent)
                cube.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        static Material Pick(System.Random random, params Material[] options) => options[random.Next(options.Length)];

        static float Range(System.Random random, float min, float max) =>
            min + (float)random.NextDouble() * (max - min);
    }
}
