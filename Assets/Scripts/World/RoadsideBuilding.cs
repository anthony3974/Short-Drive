using System.Collections.Generic;
using UnityEngine;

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
            Cube(root, "Floor", -depth / 2f - 0.5f, depth / 2f - 0.02f, -0.3f, Floor, -width / 2f + 0.02f, width / 2f - 0.02f,
                m.concrete, true);
            // A finish on the floor indoors, so it isn't bare concrete: tiles at a station, boards in a shop or house.
            // Thinner than the restroom's tiles, so the two never share a surface.
            var finish = gasStation ? m.tile : shop ? m.floor : Pick(random, m.floor, m.floor, m.concrete);
            Cube(root, "Floor finish", -depth / 2f + Thick, depth / 2f - Thick, Floor, Floor + 0.006f, -width / 2f + Thick,
                width / 2f - Thick, finish, false);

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
            // Only between the walls, so its sides never lie in the same plane as the outside of a wall.
            Cube(root, "Ceiling", -depth / 2f + Thick, depth / 2f - Thick, height - 0.1f, height, -width / 2f + Thick,
                width / 2f - Thick, m.ceiling, false);
            Cube(root, "Roof", -depth / 2f - 0.4f, depth / 2f + 0.4f, height, height + 0.3f, -width / 2f - 0.4f,
                width / 2f + 0.4f, roof, true);

            Skirting(root, m, width, depth, doorAt);
            Posters(root, random, m, width, depth, gasStation, left, right, back);

            if (gasStation)
            {
                Pumps(root, m, roof);
                PriceSign(root, m);
                Signboard(root, m, depth, doorAt, height);
                // The back wall's shelves stop short of the restroom in the corner.
                Shelves(root, random, m, width, depth, index, width / 2f - Thick - 2.5f);
                Counter(root, m, depth, index);
                Furnish(root, random, m, kind, width, depth, doorAt, index);
                Exterior(root, random, m, width, depth, doorAt);
                RoofThings(root, random, m, width, depth, height);
                Restroom(root, m, width, depth, height);
                return;
            }
            if (shop)
            {
                Shelves(root, random, m, width, depth, index, width / 2f - Thick - 0.4f);
                Counter(root, m, depth, index);
                Signboard(root, m, depth, doorAt, height);
            }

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

            Furnish(root, random, m, kind, width, depth, doorAt, index);
            Exterior(root, random, m, width, depth, doorAt);
            RoofThings(root, random, m, width, depth, height);
        }

        // Left empty and dusty: shelves along the far wall, with some tins, jars and bottles still on them. Everything on a
        // shelf is something you can take.
        static void Shelves(Transform root, System.Random random, TileBuilder.Materials m, float width, float depth,
            long index, float limit)
        {
            float back = depth / 2f - Thick, front = back - 0.5f, from = -width / 2f + Thick + 0.4f, to = limit;
            // The posts stand a centimetre proud of the boards all round, so no two faces share a plane.
            Cube(root, "Shelf post", front - 0.01f, back, 0f, 2f, from - 0.01f, from + 0.04f, m.steel, true);
            Cube(root, "Shelf post", front - 0.01f, back, 0f, 2f, to - 0.04f, to + 0.01f, m.steel, true);
            int spots = Mathf.FloorToInt((to - from) / 0.5f);
            float[] boards = { 0.4f, 0.95f, 1.5f };
            for (int b = 0; b < boards.Length; b++)
            {
                Cube(root, "Shelf", front, back, boards[b], boards[b] + 0.04f, from, to, m.wood, true);
                for (int i = 0; i < spots; i++)
                {
                    // Every spot draws from the stream whether or not it holds anything, so the rest don't move.
                    bool has = random.NextDouble() < 0.45;
                    var kind = random.NextDouble() < 0.6 ? ItemKind.Food : ItemKind.Water;
                    float z = from + (i + 0.5f) * (to - from) / spots;
                    if (has)
                        Pickup.Make(root, new Vector3((front + back) / 2f, boards[b] + 0.04f, z), kind, index,
                            b * 100 + i, m);
                }
            }
        }

        // A counter by the door side with a cash register on it, a card reader beside that, and panels down the front.
        static void Counter(Transform root, TileBuilder.Materials m, float depth, long index)
        {
            float xf = -depth / 2f + 1.2f, xb = -depth / 2f + 2.0f, top = 1.04f;
            Cube(root, "Counter", xf, xb, 0f, 1f, -1.5f, 1.5f, m.wood, true);
            Cube(root, "Counter top", xf - 0.04f, xb + 0.04f, 1f, top, -1.55f, 1.55f, m.trim, false);
            foreach (var (z0, z1) in new[] { (-1.4f, -0.5f), (-0.4f, 0.4f), (0.5f, 1.4f) })
                Cube(root, "Counter panel", xf - 0.012f, xf, 0.1f, 0.9f, z0, z1, m.roof, false);

            // The register: a frame with a cash drawer in the bottom, a deck of keys stepping up toward the back, and a
            // screen for the customer on a stalk. It faces the road, and the drawer slides out toward you.
            float rx0 = xf + 0.2f, rx1 = xf + 0.7f, c = -0.2f, half = 0.3f;
            foreach (float z in new[] { c - half, c + half - 0.04f })
                Cube(root, "Register side", rx0, rx1, top, top + 0.11f, z, z + 0.04f, m.trim, false);
            Cube(root, "Register back", rx1 - 0.04f, rx1, top, top + 0.11f, c - half + 0.04f, c + half - 0.04f, m.trim, false);
            Cube(root, "Register deck", rx0, rx1, top + 0.11f, top + 0.15f, c - half, c + half, m.trim, false);

            var drawer = new GameObject("Till drawer").transform;
            drawer.SetParent(root, false);
            void Part(string name, float x0, float x1, float y0, float y1, float z0, float z1, Material material) =>
                TileBuilder.Box(drawer, name, new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f),
                    new Vector3(x1 - x0, y1 - y0, z1 - z0), material, false);
            float lo = top, inner = c - 0.25f, outer = c + 0.25f;
            Part("Drawer floor", rx0 + 0.035f, rx1 - 0.05f, lo, lo + 0.01f, inner, outer, m.steel);
            Part("Drawer front", rx0 + 0.01f, rx0 + 0.035f, lo, top + 0.1f, inner, outer, m.trim);
            Part("Drawer handle", rx0, rx0 + 0.01f, top + 0.04f, top + 0.07f, c - 0.07f, c + 0.07f, m.dark);
            Part("Drawer back", rx1 - 0.065f, rx1 - 0.05f, lo + 0.005f, top + 0.07f, inner, outer, m.steel);
            foreach (float z in new[] { inner, outer - 0.015f })
                Part("Drawer side", rx0 + 0.035f, rx1 - 0.065f, lo + 0.005f, top + 0.07f, z, z + 0.015f, m.steel);
            foreach (float z in new[] { c - 0.08f, c + 0.08f })
                Part("Drawer divider", rx0 + 0.035f, rx1 - 0.065f, lo + 0.005f, top + 0.05f, z - 0.005f, z + 0.005f, m.steel);

            // The keys: three rows of four, each row a step higher. The last column is red, the top row steel.
            for (int i = 0; i < 3; i++)
            {
                float x = rx0 + 0.06f + i * 0.08f, step = top + 0.15f + 0.012f * (i + 1);
                Cube(root, "Register step", x - 0.01f, x + 0.07f, top + 0.15f, step, c - 0.26f, c + 0.26f, m.trim, false);
                for (int j = 0; j < 4; j++)
                {
                    float z = c - 0.105f + j * 0.07f - 0.0225f;
                    var colour = j == 3 ? m.roof : i == 0 ? m.steel : m.dark;
                    Cube(root, "Register key", x, x + 0.045f, step, step + 0.018f, z, z + 0.045f, colour, false);
                }
            }
            Cube(root, "Register stalk", rx1 - 0.1f, rx1 - 0.07f, top + 0.15f, top + 0.36f, c - 0.015f, c + 0.015f, m.steel,
                false);
            Cube(root, "Register screen frame", rx1 - 0.13f, rx1 - 0.02f, top + 0.36f, top + 0.52f, c - 0.17f, c + 0.17f,
                m.dark, false);
            Cube(root, "Register screen", rx1 - 0.14f, rx1 - 0.13f, top + 0.38f, top + 0.5f, c - 0.15f, c + 0.15f, m.cactus,
                false);
            for (int i = 0; i < 4; i++)
            {
                float z = c - 0.1f + i * 0.055f;
                Cube(root, "Register digit", rx1 - 0.145f, rx1 - 0.14f, top + 0.42f, top + 0.46f, z, z + 0.04f, m.white,
                    false);
            }
            Cube(root, "Receipt roll", rx1 - 0.22f, rx1 - 0.15f, top + 0.15f, top + 0.21f, c + 0.1f, c + 0.2f, m.white, false);

            // A card reader on the counter, beside it.
            Cube(root, "Card reader", xf + 0.35f, xf + 0.5f, top, top + 0.04f, 0.38f, 0.52f, m.dark, false);
            Cube(root, "Card reader screen", xf + 0.37f, xf + 0.48f, top + 0.04f, top + 0.046f, 0.4f, 0.5f, m.cactus, false);

            Register.Make(root, new Vector3((rx0 - 0.32f + rx1) / 2f, top + 0.275f, c),
                new Vector3(rx1 - rx0 + 0.32f, 0.55f, half * 2f), drawer, index);
        }

        // A low trim along the foot of the walls indoors, left out across the doorway.
        static void Skirting(Transform root, TileBuilder.Materials m, float width, float depth, float doorAt)
        {
            const float tall = 0.1f, thin = 0.015f;
            float x0 = -depth / 2f + Thick, x1 = depth / 2f - Thick, z0 = -width / 2f + Thick, z1 = width / 2f - Thick;
            Cube(root, "Skirting", x1 - thin, x1, Floor, Floor + tall, z0, z1, m.trim, false);
            Cube(root, "Skirting", x0 + thin, x1 - thin, Floor, Floor + tall, z0, z0 + thin, m.trim, false);
            Cube(root, "Skirting", x0 + thin, x1 - thin, Floor, Floor + tall, z1 - thin, z1, m.trim, false);
            float a = doorAt - DoorWidth / 2f, b = doorAt + DoorWidth / 2f;
            if (a - z0 > 0.05f) Cube(root, "Skirting", x0, x0 + thin, Floor, Floor + tall, z0, a, m.trim, false);
            if (z1 - b > 0.05f) Cube(root, "Skirting", x0, x0 + thin, Floor, Floor + tall, b, z1, m.trim, false);
        }

        // A few framed posters on the walls, above the furniture and clear of the windows.
        static void Posters(Transform root, System.Random random, TileBuilder.Materials m, float width, float depth,
            bool restroom, List<Hole> left, List<Hole> right, List<Hole> back)
        {
            float x1 = depth / 2f - Thick, z0 = -width / 2f + Thick, z1 = width / 2f - Thick;
            int count = random.Next(2, 5);
            var hung = new List<Vector3>();           // wall, from, to
            for (int i = 0; i < count; i++)
            {
                int wall = random.Next(3);
                float w = Range(random, 0.45f, 0.8f), h = Range(random, 0.6f, 0.95f), bottom = Range(random, 1.2f, 1.5f);
                var holes = wall == 0 ? back : wall == 1 ? left : right;
                float length = wall == 0 ? width - 2f * Thick : depth - 2f * Thick;
                float a = Range(random, -length / 2f + 0.5f + w / 2f, length / 2f - 0.5f - w / 2f);
                var colour = Pick(random, m.roof, m.cactus, m.fabric, m.steel);
                var paper = Pick(random, m.white, m.wall, m.plaster);
                bool clash = false;
                foreach (var hole in holes) clash |= a + w / 2f + 0.15f > hole.From && a - w / 2f - 0.15f < hole.To;
                // The restroom takes the corner, and a window over the doorway side is left alone too.
                if (restroom && ((wall == 0 && a + w / 2f > length / 2f - 2.4f) || (wall == 2 && a + w / 2f > length / 2f - 2.4f)))
                    clash = true;
                foreach (var other in hung)
                    clash |= (int)other.x == wall && a + w / 2f + 0.1f > other.y && a - w / 2f - 0.1f < other.z;
                if (clash) continue;
                hung.Add(new Vector3(wall, a - w / 2f, a + w / 2f));
                var spot = new Spot(wall, wall == 0 ? x1 : wall == 1 ? z0 : z1, 0f);
                spot.Box(root, "Poster frame", a - w / 2f - 0.03f, a + w / 2f + 0.03f, 0f, 0.012f, bottom - 0.03f,
                    bottom + h + 0.03f, m.trim, false);
                spot.Box(root, "Poster", a - w / 2f, a + w / 2f, 0f, 0.018f, bottom, bottom + h, paper, false);
                spot.Box(root, "Poster picture", a - w / 2f + 0.05f, a + w / 2f - 0.05f, 0f, 0.024f, bottom + h * 0.3f,
                    bottom + h - 0.06f, colour, false);
            }
        }

        // A tall sign by the road, with the price of petrol in bars.
        static void PriceSign(Transform root, TileBuilder.Materials m)
        {
            const float x = -13.6f, z = -6.8f;
            Cube(root, "Sign pole", x - 0.08f, x + 0.08f, -0.4f, 5.4f, z - 0.08f, z + 0.08f, m.steel, false);
            Cube(root, "Price sign", x - 0.15f, x + 0.15f, 3.7f, 5.5f, z - 1.0f, z + 1.0f, m.dark, false);
            foreach (float side in new[] { -1f, 1f })
            {
                float face = x + side * 0.15f, out_ = x + side * 0.17f;
                Cube(root, "Price sign top", Mathf.Min(face, out_), Mathf.Max(face, out_), 4.85f, 5.4f, z - 0.9f, z + 0.9f,
                    m.roof, false);
                for (int row = 0; row < 2; row++)
                for (int i = 0; i < 3; i++)
                {
                    float y = 4.45f - row * 0.35f, zz = z - 0.6f + i * 0.45f;
                    Cube(root, "Price digit", Mathf.Min(face, out_ + side * 0.01f), Mathf.Max(face, out_ + side * 0.01f), y,
                        y + 0.22f, zz, zz + 0.3f, m.white, false);
                }
            }
        }

        // ------------------------------------------------------------ things inside and around

        // A place against a wall (or against the outside of the front one): where it starts, how far along the wall its
        // middle is and how much room it takes. Everything is measured from the wall: 'a' along it and 'd' out from it.
        readonly struct Spot
        {
            public readonly int Side;            // 0 back wall, 1 left wall, 2 right wall, 3 front wall seen from outside
            public readonly float Base, Middle;

            public Spot(int side, float at, float middle)
            {
                Side = side;
                Base = at;
                Middle = middle;
            }

            public void Range(float along, float deep, out float x0, out float x1, out float z0, out float z1)
            {
                if (Side == 0 || Side == 3)
                {
                    x0 = Base - deep;
                    x1 = Base;
                    z0 = Middle - along / 2f;
                    z1 = Middle + along / 2f;
                }
                else
                {
                    x0 = Middle - along / 2f;
                    x1 = Middle + along / 2f;
                    z0 = Side == 1 ? Base : Base - deep;
                    z1 = Side == 1 ? Base + deep : Base;
                }
            }

            public Vector3 Point(float a, float d, float y) => Side switch
            {
                0 or 3 => new Vector3(Base - d, y, Middle + a),
                1 => new Vector3(Middle + a, y, Base + d),
                _ => new Vector3(Middle + a, y, Base - d),
            };

            // A box, 'a' from one side to the other and 'd' out from the wall.
            public void Box(Transform root, string name, float a0, float a1, float d0, float d1, float y0, float y1,
                Material material, bool solid = true)
            {
                var p = Point(a0, d0, y0);
                var q = Point(a1, d1, y1);
                Cube(root, name, Mathf.Min(p.x, q.x), Mathf.Max(p.x, q.x), y0, y1, Mathf.Min(p.z, q.z),
                    Mathf.Max(p.z, q.z), material, solid);
            }

            // A can-like shape standing at (a, d).
            public void Round(Transform root, string name, float a, float d, float y0, float y1, float radius,
                Material material, bool solid = true)
            {
                var c = Point(a, d, (y0 + y1) / 2f);
                var round = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                round.name = name;
                round.transform.SetParent(root, false);
                round.transform.localPosition = c;
                round.transform.localScale = new Vector3(radius * 2f, (y1 - y0) / 2f, radius * 2f);
                round.GetComponent<MeshRenderer>().sharedMaterial = material;
                if (!solid) Object.DestroyImmediate(round.GetComponent<Collider>());
            }
        }

        // Keeps track of what's already standing where, so nothing is put through the door, the shelves or each other.
        class Room
        {
            public readonly float X0, X1, Z0, Z1;
            readonly List<Vector4> taken = new();

            public Room(float width, float depth)
            {
                X0 = -depth / 2f + Thick;
                X1 = depth / 2f - Thick;
                Z0 = -width / 2f + Thick;
                Z1 = width / 2f - Thick;
            }

            public void Take(float x0, float x1, float z0, float z1) => taken.Add(new Vector4(x0, x1, z0, z1));

            public bool Free(float x0, float x1, float z0, float z1, float gap = 0.15f)
            {
                if (x0 < X0 || x1 > X1 || z0 < Z0 || z1 > Z1) return false;
                foreach (var t in taken)
                    if (x1 + gap > t.x && x0 - gap < t.y && z1 + gap > t.z && z0 - gap < t.w) return false;
                return true;
            }

            /// <summary>Finds room against one of the allowed walls, trying a few random places.</summary>
            public bool Find(System.Random random, float along, float deep, int[] walls, out Spot spot)
            {
                for (int tries = 0; tries < 14; tries++)
                {
                    int side = walls[random.Next(walls.Length)];
                    float lo = (side == 0 ? Z0 : X0) + along / 2f, hi = (side == 0 ? Z1 : X1) - along / 2f;
                    float middle = hi > lo ? RangeOf(random, lo, hi) : (lo + hi) / 2f;
                    float at = side == 0 ? X1 : side == 1 ? Z0 : Z1;
                    var s = new Spot(side, at, middle);
                    s.Range(along, deep, out var x0, out var x1, out var z0, out var z1);
                    if (!Free(x0, x1, z0, z1)) continue;
                    Take(x0, x1, z0, z1);
                    spot = s;
                    return true;
                }
                spot = default;
                return false;
            }
        }

        static float RangeOf(System.Random random, float min, float max) => min + (float)random.NextDouble() * (max - min);

        // Furniture and clutter inside. Shops and stations get their own things first; everything gets some of this.
        static void Furnish(Transform root, System.Random random, TileBuilder.Materials m,
            WorldShape.BuildingKind kind, float width, float depth, float doorAt, long index)
        {
            var room = new Room(width, depth);
            // Keep the doorway and a way in from it clear.
            room.Take(room.X0, room.X0 + 1.6f, doorAt - 1.1f, doorAt + 1.1f);
            bool gas = kind == WorldShape.BuildingKind.GasStation, shop = kind == WorldShape.BuildingKind.Shop;
            int[] walls = { 0, 1, 2 };
            int spotNumber = 1000;

            if (gas || shop)
            {
                // The counter, the shelves behind it and (at a station) the restroom corner are already there.
                room.Take(room.X0 + 0.95f, room.X0 + 2.1f, -1.7f, 1.7f);
                room.Take(room.X1 - 0.65f, room.X1, room.Z0, room.Z1);
                if (gas) room.Take(room.X1 - 3.1f, room.X1, room.Z1 - 2.3f, room.Z1);
                walls = new[] { 1, 2 };
                // A cold cabinet, then racks of shelves with a little still on them.
                if (room.Find(random, 1.1f, 0.7f, walls, out var fridge))
                    Fridge(root, m, fridge);
                for (int i = 0; i < (shop ? 3 : 2); i++)
                    if (room.Find(random, 1.8f, 0.45f, walls, out var rack))
                        SalesShelf(root, random, m, rack, index, ref spotNumber);
            }

            int pieces = gas || shop ? random.Next(2, 4) : random.Next(3, 6);
            for (int i = 0; i < pieces; i++)
            {
                int pick = random.Next(8);
                // A bed or a sofa belongs in a house, not a shop or a station.
                if ((gas || shop) && pick <= 3 && pick != 1 && pick != 2) pick = 4 + pick;
                if (pick == 0 && room.Find(random, 1.0f, 2.0f, walls, out var bed)) Bed(root, m, bed);
                else if (pick == 1 && room.Find(random, 1.2f, 0.55f, walls, out var cupboard)) Cupboard(root, m, cupboard);
                else if (pick == 2 && room.Find(random, 1.7f, 1.5f, walls, out var table)) TableAndChairs(root, m, table);
                else if (pick == 3 && room.Find(random, 1.9f, 0.9f, walls, out var sofa)) Sofa(root, m, sofa);
                else if (pick == 4 && room.Find(random, 1.3f, 0.65f, walls, out var crates)) Crates(root, random, m, crates);
                else if (pick == 5 && room.Find(random, 0.7f, 0.7f, walls, out var barrel)) Barrels(root, random, m, barrel);
                else if (pick == 6 && room.Find(random, 1.9f, 0.7f, walls, out var bench)) Workbench(root, m, bench);
                else if (pick == 7 && room.Find(random, 0.8f, 0.8f, walls, out var tyres)) Tyres(root, random, m, tyres, 3);
            }

            // A worn rug in the middle of the floor, for a lived-in look. Flat, so it's walked straight over.
            if (random.NextDouble() < 0.6)
            {
                float x = RangeOf(random, room.X0 + 2.2f, Mathf.Max(room.X0 + 2.3f, room.X1 - 2.2f));
                float z = RangeOf(random, room.Z0 + 1.2f, Mathf.Max(room.Z0 + 1.3f, room.Z1 - 1.2f));
                Cube(root, "Rug", x - 1.1f, x + 1.1f, Floor, Floor + 0.015f, z - 0.8f, z + 0.8f,
                    Pick(random, m.fabric, m.bedding, m.roof), false);
                Cube(root, "Rug edge", x - 0.9f, x + 0.9f, Floor + 0.015f, Floor + 0.02f, z - 0.6f, z + 0.6f, m.trim, false);
            }
        }

        static void Bed(Transform root, TileBuilder.Materials m, Spot s)
        {
            s.Box(root, "Bed frame", -0.5f, 0.5f, 0f, 2f, 0.12f, 0.4f, m.wood);
            s.Box(root, "Mattress", -0.47f, 0.47f, 0.04f, 1.96f, 0.4f, 0.56f, m.bedding, false);
            s.Box(root, "Pillow", -0.38f, 0.38f, 0.08f, 0.45f, 0.56f, 0.66f, m.white, false);
            s.Box(root, "Blanket", -0.48f, 0.48f, 0.8f, 1.97f, 0.56f, 0.59f, m.fabric, false);
            s.Box(root, "Headboard", -0.52f, 0.52f, 0f, 0.08f, 0.4f, 1.1f, m.wood);
            s.Box(root, "Footboard", -0.52f, 0.52f, 1.94f, 2.02f, 0.13f, 0.6f, m.wood);
        }

        static void Cupboard(Transform root, TileBuilder.Materials m, Spot s)
        {
            s.Box(root, "Cupboard", -0.6f, 0.6f, 0f, 0.55f, 0f, 1.9f, m.wood);
            s.Box(root, "Cupboard top", -0.64f, 0.64f, 0f, 0.6f, 1.9f, 1.95f, m.trim, false);
            s.Box(root, "Cupboard seam", -0.01f, 0.01f, 0.55f, 0.57f, 0.08f, 1.82f, m.dark, false);
            s.Box(root, "Cupboard drawers", -0.56f, 0.56f, 0.55f, 0.565f, 0.5f, 0.54f, m.dark, false);
            foreach (float a in new[] { -0.12f, 0.12f })
                s.Box(root, "Handle", a - 0.015f, a + 0.015f, 0.57f, 0.62f, 1.0f, 1.25f, m.steel, false);
        }

        static void TableAndChairs(Transform root, TileBuilder.Materials m, Spot s)
        {
            s.Box(root, "Table top", -0.8f, 0.8f, 0.05f, 0.85f, 0.74f, 0.79f, m.wood);
            foreach (float a in new[] { -0.72f, 0.72f })
            foreach (float d in new[] { 0.12f, 0.78f })
                s.Box(root, "Table leg", a - 0.03f, a + 0.03f, d - 0.03f, d + 0.03f, 0f, 0.74f, m.wood, false);
            s.Box(root, "Tablecloth", -0.4f, 0.4f, 0.25f, 0.65f, 0.79f, 0.795f, m.roof, false);
            foreach (float a in new[] { -0.45f, 0.45f })
            {
                s.Box(root, "Chair seat", a - 0.2f, a + 0.2f, 0.95f, 1.35f, 0.42f, 0.47f, m.wood, false);
                s.Box(root, "Chair back", a - 0.2f, a + 0.2f, 1.31f, 1.35f, 0.47f, 0.92f, m.wood, false);
                foreach (float da in new[] { -0.17f, 0.17f })
                foreach (float d in new[] { 0.98f, 1.32f })
                    s.Box(root, "Chair leg", a + da - 0.02f, a + da + 0.02f, d - 0.02f, d + 0.02f, 0f, 0.42f, m.wood,
                        false);
            }
            // A tin mug on the table, to look used.
            s.Round(root, "Mug", 0.55f, 0.45f, 0.79f, 0.88f, 0.045f, m.steel, false);
        }

        static void Sofa(Transform root, TileBuilder.Materials m, Spot s)
        {
            s.Box(root, "Sofa base", -0.95f, 0.95f, 0f, 0.9f, 0.08f, 0.42f, m.fabric);
            s.Box(root, "Sofa back", -0.95f, 0.95f, 0f, 0.22f, 0.42f, 0.95f, m.fabric);
            foreach (float a in new[] { -0.95f, 0.8f })
                s.Box(root, "Sofa arm", a, a + 0.15f, 0.22f, 0.9f, 0.42f, 0.66f, m.fabric);
            foreach (float a in new[] { -0.45f, 0.45f })
                s.Box(root, "Cushion", a - 0.38f, a + 0.38f, 0.25f, 0.85f, 0.42f, 0.52f, m.bedding, false);
            s.Box(root, "Throw pillow", 0.55f, 0.85f, 0.25f, 0.5f, 0.52f, 0.78f, m.roof, false);
        }

        static void Crates(Transform root, System.Random random, TileBuilder.Materials m, Spot s)
        {
            for (int i = 0; i < 2; i++)
            {
                float a = i == 0 ? -0.33f : 0.33f;
                int stack = random.Next(1, 4);
                for (int h = 0; h < stack; h++)
                {
                    float y = h * 0.5f, shift = h % 2 == 0 ? 0f : 0.04f;
                    s.Box(root, "Crate", a - 0.3f + shift, a + 0.3f + shift, 0f, 0.6f, y, y + 0.5f, m.wood, h == 0);
                    s.Box(root, "Crate slats", a - 0.31f + shift, a + 0.31f + shift, -0.01f, 0.61f, y + 0.2f, y + 0.3f,
                        m.trim, false);
                }
            }
        }

        static void Barrels(Transform root, System.Random random, TileBuilder.Materials m, Spot s)
        {
            var paint = Pick(random, m.steel, m.roof, m.dark);
            s.Round(root, "Barrel", 0f, 0.35f, 0f, 0.9f, 0.3f, paint);
            foreach (float y in new[] { 0.15f, 0.7f })
                s.Round(root, "Barrel hoop", 0f, 0.35f, y, y + 0.06f, 0.31f, m.trim, false);
            s.Round(root, "Barrel lid", 0f, 0.35f, 0.9f, 0.93f, 0.26f, m.dark, false);
        }

        static void Tyres(Transform root, System.Random random, TileBuilder.Materials m, Spot s, int most)
        {
            int count = random.Next(2, most + 1);
            for (int i = 0; i < count; i++)
            {
                s.Round(root, "Tyre", 0f, 0.4f, i * 0.2f, i * 0.2f + 0.2f, 0.36f, m.dark, i == 0);
                s.Round(root, "Hub", 0f, 0.4f, i * 0.2f + 0.19f, i * 0.2f + 0.2f + 0.005f, 0.2f, m.steel, false);
            }
        }

        static void Workbench(Transform root, TileBuilder.Materials m, Spot s)
        {
            s.Box(root, "Bench top", -0.95f, 0.95f, 0f, 0.7f, 0.9f, 0.97f, m.wood);
            foreach (float a in new[] { -0.9f, 0.85f })
                s.Box(root, "Bench side", a, a + 0.05f, 0f, 0.7f, 0f, 0.9f, m.wood);
            s.Box(root, "Bench shelf", -0.85f, 0.85f, 0.02f, 0.68f, 0.3f, 0.34f, m.wood, false);
            s.Box(root, "Vice", 0.55f, 0.75f, 0.1f, 0.35f, 0.97f, 1.12f, m.steel, false);
            s.Box(root, "Toolbox", -0.7f, -0.25f, 0.15f, 0.45f, 0.97f, 1.15f, m.roof, false);
            // A pegboard on the wall, with tools hung from it.
            s.Box(root, "Pegboard", -0.9f, 0.9f, 0f, 0.04f, 1.25f, 2.05f, m.wood, false);
            for (int i = 0; i < 5; i++)
            {
                float a = -0.7f + i * 0.35f;
                s.Box(root, "Tool", a - 0.02f, a + 0.02f, 0.04f, 0.1f, 1.4f, 1.4f + 0.25f + (i % 2) * 0.15f, m.steel,
                    false);
            }
        }

        static void Fridge(Transform root, TileBuilder.Materials m, Spot s)
        {
            s.Box(root, "Fridge", -0.5f, 0.5f, 0f, 0.7f, 0f, 1.9f, m.white);
            // Doors on the front, proud of the body so nothing sits flush with it.
            s.Box(root, "Fridge door top", -0.45f, 0.45f, 0.7f, 0.74f, 1.3f, 1.82f, m.trim, false);
            s.Box(root, "Fridge door bottom", -0.45f, 0.45f, 0.7f, 0.74f, 0.08f, 1.26f, m.trim, false);
            s.Box(root, "Fridge handle", 0.34f, 0.38f, 0.74f, 0.79f, 0.7f, 1.2f, m.steel, false);
            s.Box(root, "Fridge sign", -0.4f, 0.4f, 0.05f, 0.65f, 1.9f, 1.98f, m.roof, false);
        }

        // A free-standing rack of shelves against a wall, with the odd tin or bottle still on it.
        static void SalesShelf(Transform root, System.Random random, TileBuilder.Materials m, Spot s, long index,
            ref int spotNumber)
        {
            foreach (float a in new[] { -0.93f, 0.9f })
                s.Box(root, "Rack post", a, a + 0.03f, -0.01f, 0.46f, 0f, 1.7f, m.steel, false);
            s.Box(root, "Rack back", -0.9f, 0.9f, 0f, 0.02f, 0.1f, 1.7f, m.wood, false);
            foreach (float y in new[] { 0.35f, 0.85f, 1.35f })
            {
                s.Box(root, "Rack board", -0.9f, 0.9f, 0.02f, 0.45f, y, y + 0.03f, m.wood, false);
                for (int i = 0; i < 6; i++)
                {
                    bool has = random.NextDouble() < 0.3;
                    var kind = random.NextDouble() < 0.6 ? ItemKind.Food : ItemKind.Water;
                    float a = -0.75f + i * 0.3f;
                    int spot = spotNumber++;
                    if (has) Pickup.Make(root, s.Point(a, 0.24f, y + 0.03f), kind, index, spot, m);
                }
            }
        }

        // A small tiled room in the back corner, walled off, with a doorway, a proper toilet, a sink and a mirror.
        static void Restroom(Transform root, TileBuilder.Materials m, float width, float depth, float height)
        {
            const float size = 2.2f, thin = 0.1f, door = 0.9f, doorTop = 2.1f;
            float x1 = depth / 2f - Thick, z1 = width / 2f - Thick;
            float xs = x1 - size, zs = z1 - size, top = height - 0.1f;

            // Tiles on the floor, and the two walls that close the room in. The doorway is in the one facing the road.
            Cube(root, "Restroom floor", xs, x1, Floor, Floor + 0.01f, zs, z1, m.tile, false);
            float gapFrom = z1 - 0.3f - door, gapTo = z1 - 0.3f;
            Cube(root, "Restroom wall", xs, x1, 0f, top, zs, zs + thin, m.plaster, true);
            Cube(root, "Restroom wall", xs, xs + thin, 0f, top, zs + thin, gapFrom, m.plaster, true);
            Cube(root, "Restroom wall", xs, xs + thin, 0f, top, gapTo, z1, m.plaster, true);
            Cube(root, "Restroom lintel", xs, xs + thin, doorTop, top, gapFrom, gapTo, m.plaster, true);
            foreach (float z in new[] { gapFrom, gapTo - 0.05f })
                Cube(root, "Restroom door frame", xs - 0.03f, xs + thin + 0.03f, 0f, doorTop, z, z + 0.05f, m.trim, false);
            Cube(root, "Restroom door frame", xs - 0.03f, xs + thin + 0.03f, doorTop - 0.05f, doorTop, gapFrom + 0.05f,
                gapTo - 0.05f, m.trim, false);

            // The toilet against the back wall: pedestal, bowl, seat, cistern and a lid standing against it.
            var wc = new Spot(0, x1, zs + 0.65f);
            wc.Box(root, "Toilet pedestal", -0.12f, 0.12f, 0.12f, 0.45f, 0f, 0.35f, m.white);
            wc.Box(root, "Toilet bowl", -0.2f, 0.2f, 0.15f, 0.68f, 0.33f, 0.42f, m.white, false);
            wc.Box(root, "Toilet seat", -0.19f, 0.19f, 0.2f, 0.66f, 0.42f, 0.45f, m.trim, false);
            wc.Box(root, "Toilet cistern", -0.22f, 0.22f, 0.01f, 0.2f, 0.4f, 0.88f, m.white);
            wc.Box(root, "Toilet lid", -0.17f, 0.17f, 0.2f, 0.23f, 0.45f, 0.86f, m.trim, false);
            wc.Box(root, "Flush button", -0.04f, 0.04f, 0.1f, 0.14f, 0.88f, 0.92f, m.steel, false);
            wc.Box(root, "Toilet paper", 0.34f, 0.42f, 0.02f, 0.12f, 0.6f, 0.74f, m.white, false);
            Toilet.Make(root, wc.Point(0f, 0.4f, 0.4f), new Vector3(1f, 1f, 0.9f));

            // A sink in the other corner with a tap, and a mirror on the wall over it.
            var sink = new Spot(0, x1, z1 - 0.5f);
            sink.Box(root, "Sink pedestal", -0.06f, 0.06f, 0.1f, 0.25f, 0f, 0.75f, m.white);
            sink.Box(root, "Sink basin", -0.26f, 0.26f, 0.005f, 0.45f, 0.75f, 0.9f, m.white);
            // Standing a little above the basin, so the two never share a surface.
            sink.Box(root, "Sink water", -0.2f, 0.2f, 0.06f, 0.4f, 0.9f, 0.906f, m.tile, false);
            sink.Box(root, "Tap", -0.02f, 0.02f, 0.03f, 0.12f, 0.9f, 0.98f, m.steel, false);
            // The mirror is polished metal, set into its frame and standing a little proud of it.
            sink.Box(root, "Mirror frame", -0.3f, 0.3f, 0.005f, 0.03f, 1.17f, 1.95f, m.trim, false);
            sink.Box(root, "Mirror", -0.26f, 0.26f, 0.025f, 0.036f, 1.21f, 1.91f, m.steel, false);
            // A bin by the door, and a stripe of darker tile along the wall.
            sink.Round(root, "Bin", -1.25f, 0.2f, 0f, 0.4f, 0.14f, m.dark);
        }

        // A board over the door saying what the place was.
        static void Signboard(Transform root, TileBuilder.Materials m, float depth, float doorAt, float height)
        {
            float top = Mathf.Min(height - 0.12f, DoorHeight + 0.6f);
            if (top - (DoorHeight + 0.12f) < 0.25f) return;
            Cube(root, "Sign", -depth / 2f - 0.1f, -depth / 2f, DoorHeight + 0.12f, top, doorAt - 1.1f, doorAt + 1.1f, m.dark,
                false);
            Cube(root, "Sign stripe", -depth / 2f - 0.12f, -depth / 2f - 0.1f, DoorHeight + 0.2f, top - 0.08f,
                doorAt - 1.0f, doorAt + 1.0f, m.roof, false);
        }

        // Odd things left outside, beside the door and out of its way.
        static void Exterior(Transform root, System.Random random, TileBuilder.Materials m, float width, float depth,
            float doorAt)
        {
            float front = -depth / 2f - 0.6f;
            int count = random.Next(1, 4);
            var used = new List<float>();
            for (int i = 0; i < count; i++)
            {
                float z = RangeOf(random, -width / 2f + 0.8f, width / 2f - 0.8f);
                bool clash = Mathf.Abs(z - doorAt) < 2.6f;
                foreach (float other in used) clash |= Mathf.Abs(z - other) < 1.6f;
                int pick = random.Next(5);
                if (clash) continue;
                used.Add(z);
                var s = new Spot(3, front, z);
                if (pick == 0) Barrels(root, random, m, s);
                else if (pick == 1) Crates(root, random, m, s);
                else if (pick == 2) Tyres(root, random, m, s, 4);
                else if (pick == 3) Bench(root, m, s);
                else Planter(root, m, s);
            }
        }

        static void Bench(Transform root, TileBuilder.Materials m, Spot s)
        {
            s.Box(root, "Bench seat", -0.8f, 0.8f, 0f, 0.42f, 0.45f, 0.5f, m.wood);
            s.Box(root, "Bench back", -0.8f, 0.8f, 0f, 0.05f, 0.5f, 0.95f, m.wood, false);
            foreach (float a in new[] { -0.7f, 0.7f })
                s.Box(root, "Bench leg", a - 0.04f, a + 0.04f, 0.04f, 0.38f, 0f, 0.45f, m.steel, false);
        }

        // A dried-up pot with a spiky plant.
        static void Planter(Transform root, TileBuilder.Materials m, Spot s)
        {
            s.Round(root, "Pot", 0f, 0.3f, 0f, 0.45f, 0.25f, m.roof);
            s.Round(root, "Pot rim", 0f, 0.3f, 0.4f, 0.47f, 0.28f, m.trim, false);
            for (int i = 0; i < 5; i++)
            {
                float a = (i - 2) * 0.07f;
                s.Box(root, "Leaf", a - 0.015f, a + 0.015f, 0.28f + (i % 2) * 0.04f, 0.32f + (i % 2) * 0.04f, 0.47f,
                    0.75f + (i % 3) * 0.12f, m.cactus, false);
            }
        }

        // Vents, a tank and a low wall round the edge of the roof.
        static void RoofThings(Transform root, System.Random random, TileBuilder.Materials m, float width, float depth,
            float height)
        {
            float top = height + 0.3f, x = depth / 2f + 0.4f, z = width / 2f + 0.4f, edge = 0.12f, wall = 0.28f;
            Cube(root, "Parapet front", -x, -x + edge, top, top + wall, -z, z, m.trim, false);
            Cube(root, "Parapet back", x - edge, x, top, top + wall, -z, z, m.trim, false);
            Cube(root, "Parapet left", -x + edge, x - edge, top, top + wall, -z, -z + edge, m.trim, false);
            Cube(root, "Parapet right", -x + edge, x - edge, top, top + wall, z - edge, z, m.trim, false);

            float at = RangeOf(random, -z + 1.5f, z - 1.5f), back = RangeOf(random, -x + 1.5f, x - 1.5f);
            if (random.NextDouble() < 0.5)
            {
                // A water tank on legs.
                foreach (float dx in new[] { -0.4f, 0.4f })
                foreach (float dz in new[] { -0.4f, 0.4f })
                    Cube(root, "Tank leg", back + dx - 0.04f, back + dx + 0.04f, top, top + 0.7f, at + dz - 0.04f,
                        at + dz + 0.04f, m.steel, false);
                var tank = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tank.name = "Water tank";
                tank.transform.SetParent(root, false);
                tank.transform.localPosition = new Vector3(back, top + 1.25f, at);
                tank.transform.localScale = new Vector3(1.1f, 0.55f, 1.1f);
                tank.GetComponent<MeshRenderer>().sharedMaterial = m.steel;
                Object.DestroyImmediate(tank.GetComponent<Collider>());
            }
            else
            {
                // A boxy vent with a pipe.
                Cube(root, "Vent", back - 0.5f, back + 0.5f, top, top + 0.55f, at - 0.4f, at + 0.4f, m.steel, false);
                Cube(root, "Vent pipe", back - 0.1f, back + 0.1f, top + 0.55f, top + 1.2f, at - 0.1f, at + 0.1f, m.dark, false);
            }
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
                // A pane runs a centimetre into the wall round it, so its edges never lie in the wall's own faces.
                if (glass)
                {
                    a -= 0.01f;
                    b += 0.01f;
                    bottom -= 0.01f;
                    top += 0.01f;
                }
                // Glass is a thin pane in the middle of the wall's thickness, and isn't solid.
                float thick = glass ? 0.04f : Thick, at = fixedAt + (Thick - thick) / 2f;
                var mat = glass ? m.glass : material;
                if (runsAlongX) Cube(root, name, a, b, bottom, top, at, at + thick, mat, !glass);
                else Cube(root, name, at, at + thick, bottom, top, a, b, mat, !glass);
            }

            // Trim round each opening, a little proud of the wall on both sides.
            void Frame(Hole h)
            {
                const float rim = 0.07f;
                float thick = Thick + 0.08f, at = fixedAt - 0.04f;
                void Strip(float a, float b, float bottom, float top)
                {
                    if (runsAlongX) Cube(root, name + " trim", a, b, bottom, top, at, at + thick, m.trim, false);
                    else Cube(root, name + " trim", at, at + thick, bottom, top, a, b, m.trim, false);
                }
                // The sides run the full height and the top and bottom fit between them, so no two strips overlap.
                Strip(h.From, h.From + rim, h.Bottom, h.Top);
                Strip(h.To - rim, h.To, h.Bottom, h.Top);
                Strip(h.From + rim, h.To - rim, h.Top - rim, h.Top);
                if (h.Glass) Strip(h.From + rim, h.To - rim, h.Bottom, h.Bottom + rim);
            }

            foreach (var h in holes)
            {
                Frame(h);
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
            TileBuilder.SeeThrough(cube.GetComponent<MeshRenderer>());
        }

        static Material Pick(System.Random random, params Material[] options) => options[random.Next(options.Length)];

        static float Range(System.Random random, float min, float max) =>
            min + (float)random.NextDouble() * (max - min);
    }
}
