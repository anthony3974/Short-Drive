using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShortDrive
{
    /// <summary>
    /// Makes the house from the floor plan in Docs/starter-house.svg: walls with real windows and doorways, a gable roof,
    /// doors that open, an open garage with shelving, a driveway and simple furniture. Everything is boxes, gathered into one mesh per
    /// material to keep it cheap on a phone.
    /// </summary>
    public static class HomeBuilder
    {
        const float Depth = Home.Depth, Floor = Home.FloorHeight, Top = Home.CeilingHeight;
        const float North = Home.NorthEnd, South = Home.SouthEnd;
        const float Outer = 0.2f;
        const float DoorHead = Floor + 2.1f, GarageHead = 2.4f;
        // The roof's ridge runs along the road, so it slopes down to the front and the back.
        const float RoofSlope = 0.49f, Overhang = 0.45f, GableOverhang = 0.35f;
        // Shadows have limited detail: unless the roof and ceiling are thick, and the roof stands a little above the
        // ceiling where it comes down to the walls, the sun can show along the walls' tops.
        const float CeilingThickness = 0.45f, RoofThickness = 0.3f, RoofLift = 0.15f;
        const float PaveLift = 0.025f;
        // Shadows are pulled in a little from every edge, so where things only touch, sunlight leaks between them.
        // Walls therefore run on into the roof, the ground and each other.
        const float Lap = 0.1f;

        // The garage has no door, only this way in.
        const float GarageWayFrom = 0f, GarageWayTo = 3.4f;
        // The driveway runs from the garage down to the road, centred on the way in and wider than it.
        const float DrivewayWidth = 7.5f;
        const float DrivewayMiddle = (GarageWayFrom + GarageWayTo) * 0.5f;

        /// <summary>Whether a place in front of the house is on the driveway, or within a margin of it.</summary>
        public static bool NearDriveway(float x, float y, float margin) =>
            x < 0f && Mathf.Abs(y - DrivewayMiddle) < DrivewayWidth * 0.5f + margin;

        // A hole through a wall: from and to along the wall, bottom and top.
        readonly struct Opening
        {
            public readonly float From, To, Sill, Head;

            Opening(float from, float to, float sill, float head)
            {
                From = from;
                To = to;
                Sill = sill;
                Head = head;
            }

            public static Opening Door(float from, float to) => new(from, to, 0f, DoorHead);
            public static Opening Garage(float from, float to) => new(from, to, 0f, GarageHead);
            public static Opening Window(float from, float to, float sill = 0.9f, float head = 2.1f) =>
                new(from, to, Floor + sill, Floor + head);
        }

        public static Home Build(WorldShape shape, TileBuilder.Materials m, Transform parent)
        {
            var building = shape.BuildingAt(0);
            var root = new GameObject("Home");
            root.transform.SetParent(parent, false);
            // Local -X faces the road, as for the other buildings.
            root.transform.localPosition =
                new Vector3((float)building.X, shape.RoadHeight(building.Z), (float)building.Z);
            var home = root.AddComponent<Home>();

            var house = new Boxes(root.transform, "House");
            var roof = new Boxes(root.transform, "Roof");
            Walls(house, m);
            Floors(house, m);
            Roof(roof, m);
            Furniture(house, m);
            Shelving(house, m);
            Driveway(house, m, shape, building);
            Supplies(root.transform, m);
            house.Finish();
            roof.Finish();

            // Hinge, the free edge when shut, and the free edge when open.
            home.frontDoor = SwingDoor(root.transform, m, m.door, "Front Door", "front door",
                new Vector2(0.17f, 7.8f), new Vector2(0.17f, 8.8f), new Vector2(1.17f, 7.8f));
            home.garageSideDoor = SwingDoor(root.transform, m, m.door, "Garage Side Door", "door",
                new Vector2(5.4f, 4.72f), new Vector2(4.5f, 4.72f), new Vector2(5.4f, 5.62f));
            home.bathroomDoor = SwingDoor(root.transform, m, m.wood, "Bathroom Door", "door",
                new Vector2(0.85f, 9.47f), new Vector2(1.65f, 9.47f), new Vector2(0.85f, 10.27f));
            home.bedroomDoor = SwingDoor(root.transform, m, m.wood, "Bedroom Door", "door",
                new Vector2(2.7f, 9.47f), new Vector2(3.6f, 9.47f), new Vector2(2.7f, 10.37f));
            // A glass door on the shower, hinged at the wall and swinging out into the bathroom.
            home.showerDoor = SwingDoor(root.transform, m, m.glass, "Shower Door", "shower door",
                new Vector2(0.2f, 11.8f), new Vector2(1.08f, 11.8f), new Vector2(0.2f, 10.92f));
            // Glass is drawn from both sides, so a leaf lying flat against the wall would fight the wall for the same
            // pixels. It stops short of that, a little off the wall.
            home.showerDoor.openAngle *= 0.88f;
            return home;
        }

        // ---------------------------------------------------------------- walls, floors and roof

        static void Walls(Boxes b, TileBuilder.Materials m)
        {
            // Front and back run the whole width; the ends fit between them.
            WallAlongY(b, m, 0f, Outer, North, South,
                Opening.Garage(GarageWayFrom, GarageWayTo), Opening.Window(5.4f, 7.0f), Opening.Door(7.8f, 8.8f),
                Opening.Window(10.7f, 11.4f, 1.4f, 2.0f));
            WallAlongY(b, m, Depth - Outer, Depth, North, South,
                Opening.Window(5.7f, 6.7f, 1.15f), Opening.Window(7.5f, 8.9f), Opening.Window(10.4f, 11.9f));
            const float west = Outer - Lap, east = Depth - Outer + Lap;
            WallAlongX(b, m, North, North + Outer, west, east);
            WallAlongX(b, m, South - Outer, South, west, east, Opening.Window(3.7f, 5.1f));

            // Inside: garage and living room, living room and the back rooms, bathroom and bedroom.
            WallAlongX(b, m, Home.GarageEnd, 4.75f, west, east, Opening.Door(4.5f, 5.4f));
            WallAlongX(b, m, 9.35f, 9.5f, west, east, Opening.Door(0.85f, 1.65f), Opening.Door(2.7f, 3.6f));
            WallAlongY(b, m, 2.2f, 2.35f, 9.5f - Lap, South - Outer + Lap);
        }

        // A wall running along the plan's Y, between x0 and x1. Openings are in order.
        static void WallAlongY(Boxes b, TileBuilder.Materials m, float x0, float x1, float y0, float y1,
            params Opening[] openings) => Wall(b, m, true, x0, x1, y0, y1, openings);

        static void WallAlongX(Boxes b, TileBuilder.Materials m, float y0, float y1, float x0, float x1,
            params Opening[] openings) => Wall(b, m, false, y0, y1, x0, x1, openings);

        static void Wall(Boxes b, TileBuilder.Materials m, bool alongY, float near, float far, float from, float to,
            Opening[] openings)
        {
            void Piece(float a, float c, float bottom, float top)
            {
                if (c - a < 0.001f || top - bottom < 0.001f) return;
                if (bottom <= 0f) bottom = -Lap;
                if (top >= Top) top = Top + RoofLift + Lap;
                var (x0, x1, y0, y1) = alongY ? (near, far, a, c) : (a, c, near, far);
                b.Box(x0, x1, y0, y1, bottom, top, normal => WallFace(m, normal, x0, x1, y0, y1), true);
            }

            float at = from;
            foreach (var o in openings)
            {
                Piece(at, o.From, 0f, Top);
                Piece(o.From, o.To, 0f, o.Sill);
                Piece(o.From, o.To, o.Head, Top);
                at = o.To;
                if (o.Sill > Floor) Window(b, m, alongY, near, far, o);
            }
            Piece(at, to, 0f, Top);
        }

        // Stucco on faces that look out of the house; paint inside, a shade darker one way so corners show.
        static Material WallFace(TileBuilder.Materials m, Vector3 normal, float x0, float x1, float y0, float y1)
        {
            // In the house's space +X is the plan's +X, and +Z is the plan's -Y.
            bool outside = (normal.x < -0.5f && x0 <= 0.001f) || (normal.x > 0.5f && x1 >= Depth - 0.001f) ||
                           (normal.z > 0.5f && y0 <= North + 0.001f) || (normal.z < -0.5f && y1 >= South - 0.001f);
            if (outside) return m.wall;
            return Mathf.Abs(normal.x) > 0.5f ? m.plaster : m.plasterShade;
        }

        // A frame round the hole, a bar down the middle and a pane of glass.
        static void Window(Boxes b, TileBuilder.Materials m, bool alongY, float near, float far, Opening o)
        {
            const float frame = 0.06f, proud = 0.025f;
            void Bar(float a, float c, float bottom, float top, float depthIn, Material material, bool solid)
            {
                float middle = (near + far) * 0.5f, half = (far - near) * 0.5f + depthIn;
                if (alongY) b.Box(middle - half, middle + half, a, c, bottom, top, _ => material, solid);
                else b.Box(a, c, middle - half, middle + half, bottom, top, _ => material, solid);
            }

            Bar(o.From, o.To, o.Sill, o.Sill + frame, proud, m.trim, false);
            Bar(o.From, o.To, o.Head - frame, o.Head, proud, m.trim, false);
            Bar(o.From, o.From + frame, o.Sill + frame, o.Head - frame, proud, m.trim, false);
            Bar(o.To - frame, o.To, o.Sill + frame, o.Head - frame, proud, m.trim, false);
            float centre = (o.From + o.To) * 0.5f, thin = -(far - near) * 0.5f;
            Bar(centre - frame * 0.4f, centre + frame * 0.4f, o.Sill + frame, o.Head - frame, thin + 0.025f, m.trim,
                false);
            // The pane runs a centimetre under the frame round it, so its edges don't lie in the frame's faces.
            Bar(o.From + frame - 0.01f, o.To - frame + 0.01f, o.Sill + frame - 0.01f, o.Head - frame + 0.01f,
                thin + 0.008f, m.glass, true);
        }

        static void Floors(Boxes b, TileBuilder.Materials m)
        {
            void Slab(float x0, float x1, float y0, float y1, Material material) =>
                b.Box(x0, x1, y0, y1, 0f, Floor, _ => material, true);

            Slab(Outer, Depth - Outer, 4.75f, 9.35f, m.floor);
            Slab(2.35f, Depth - Outer, 9.5f, South - Outer, m.floor);
            Slab(Outer, 2.2f, 9.5f, South - Outer, m.tile);
            // In the doorways.
            Slab(0f, Outer, 7.8f, 8.8f, m.floor);
            Slab(4.5f, 5.4f, Home.GarageEnd, 4.75f, m.floor);
            Slab(0.85f, 1.65f, 9.35f, 9.5f, m.floor);
            Slab(2.7f, 3.6f, 9.35f, 9.5f, m.floor);
            // The garage's is just a skin over the ground, so the car rolls straight out.
            b.Flat(0f, Outer, GarageWayFrom, GarageWayTo, PaveLift, m.concrete);
            b.Flat(Outer, Depth - Outer, North + Outer, Home.GarageEnd, PaveLift, m.concrete);
            // The front step.
            b.Box(-0.8f, 0f, 7.55f, 9.05f, 0f, Floor * 0.5f, _ => m.concrete, true);
        }

        // Two slopes meeting at a ridge, triangles of wall under them at each end, and a flat ceiling indoors.
        static void Roof(Boxes b, TileBuilder.Materials m)
        {
            const float ridge = Depth * 0.5f;
            // The underside rests on the front and back walls and hangs a little lower at the eaves.
            float Under(float x) => Top + RoofLift + RoofSlope * Mathf.Min(x, Depth - x);

            Material Tiles(Vector3 normal) => normal.y < -0.5f ? m.trim : m.roof;
            foreach (float eave in new[] { -Overhang, Depth + Overhang })
                b.Prism(new Vector2[]
                {
                    new(eave, Under(eave)), new(ridge, Under(ridge)), new(ridge, Under(ridge) + RoofThickness),
                    new(eave, Under(eave) + RoofThickness),
                }, North - GableOverhang, South + GableOverhang, Tiles);

            // How high the end walls and the ceiling reach at the front and back, tucked up inside the roof.
            const float tuck = RoofThickness * 0.5f, side = Top + RoofLift + tuck;
            var gable = new Vector2[]
            {
                new(0f, Top), new(Depth, Top), new(Depth, side), new(ridge, Under(ridge) + tuck), new(0f, side),
            };
            b.Prism(gable, North, North + Outer, normal => normal.z > 0.5f ? m.wall : m.plasterShade);
            b.Prism(gable, South - Outer, South, normal => normal.z < -0.5f ? m.wall : m.plasterShade);

            // Kept just inside the walls, and cut away where the roof comes down to meet them.
            const float inset = 0.01f, full = (CeilingThickness - RoofLift - tuck) / RoofSlope;
            b.Prism(new Vector2[]
                {
                    new(inset, Top), new(Depth - inset, Top), new(Depth - inset, side),
                    new(Depth - full, Top + CeilingThickness), new(full, Top + CeilingThickness), new(inset, side),
                }, North + inset, South - inset, normal => normal.y < -0.5f ? m.ceiling : m.plaster);
            b.Solid(0f, Depth, North, South, Top, Top + CeilingThickness);
        }

        // From the front of the house to the road's edge, following the ground.
        static void Driveway(Boxes b, TileBuilder.Materials m, WorldShape shape, WorldShape.Building building)
        {
            float edge = (float)(shape.RoadX(building.Z) - building.X) + shape.HalfRoad + Depth * 0.5f;
            float ground = shape.RoadHeight(building.Z);
            Vector3 At(float x, float y)
            {
                var local = Home.Local(x, y);
                local.y = shape.Height(building.X + local.x, building.Z + local.z) - ground + PaveLift;
                return local;
            }

            // In squares of a metre or so, to follow the ground.
            int along = Mathf.Max(1, Mathf.CeilToInt(-edge)), across = Mathf.CeilToInt(DrivewayWidth);
            float side = DrivewayMiddle - DrivewayWidth * 0.5f;
            for (int i = 0; i < along; i++)
            for (int j = 0; j < across; j++)
            {
                float x0 = Mathf.Lerp(edge, 0f, (float)i / along), x1 = Mathf.Lerp(edge, 0f, (i + 1f) / along);
                float y0 = side + DrivewayWidth * j / across, y1 = side + DrivewayWidth * (j + 1) / across;
                b.Quad(At(x0, y1), At(x0, y0), At(x1, y0), At(x1, y1), m.concrete);
            }
        }

        // Open shelves along the garage's end wall: steel posts and four wooden boards.
        static void Shelving(Boxes b, TileBuilder.Materials m)
        {
            const float back = North + Outer, front = back + 0.55f, from = 0.45f, to = 6.35f, post = 0.05f;
            const int bays = 4;
            for (int i = 0; i <= bays; i++)
            {
                float x = Mathf.Lerp(from, to - post, (float)i / bays);
                // A few millimetres bigger than the boards they hold, so no two faces share a plane.
                foreach (float y in new[] { back + 0.01f, front - post + 0.01f })
                    b.Box(x - 0.005f, x + post + 0.005f, y, y + post, 0f, 2.1f, _ => m.steel, true);
            }
            foreach (float height in new[] { 0.3f, 0.85f, 1.4f, 1.95f })
                b.Box(from, to, back, front, height, height + 0.04f, _ => m.wood, true);
        }

        // A little food and water to start with: on the kitchen counter and the garage shelves.
        static void Supplies(Transform root, TileBuilder.Materials m)
        {
            const float shelfY = North + Outer + 0.27f;
            var items = new (float x, float y, float up, ItemKind kind)[]
            {
                (6.3f, 5.65f, Floor + 0.9f, ItemKind.Food), (6.3f, 7.25f, Floor + 0.9f, ItemKind.Water),
                (1.2f, shelfY, 0.89f, ItemKind.Water), (2.0f, shelfY, 0.89f, ItemKind.Food),
                (3.1f, shelfY, 1.44f, ItemKind.Food), (4.4f, shelfY, 1.44f, ItemKind.Water),
                (5.2f, shelfY, 0.34f, ItemKind.Water),
            };
            Toilet.Make(root, Home.Local(1.92f, 12.28f, Floor + 0.4f), new Vector3(0.8f, 0.8f, 0.7f));
            for (int i = 0; i < items.Length; i++)
                Pickup.Make(root, Home.Local(items[i].x, items[i].y, items[i].up), items[i].kind, 0, i, m);
        }

        // ---------------------------------------------------------------- furniture

        static void Furniture(Boxes b, TileBuilder.Materials m)
        {
            // Heights are above the indoor floor.
            void Part(float x0, float x1, float y0, float y1, float bottom, float top, Material material,
                bool solid = true) => b.Box(x0, x1, y0, y1, Floor + bottom, Floor + top, _ => material, solid);

            void Table(float x0, float x1, float y0, float y1, float height)
            {
                Part(x0, x1, y0, y1, height - 0.06f, height, m.wood);
                foreach (float x in new[] { x0 + 0.05f, x1 - 0.11f })
                foreach (float y in new[] { y0 + 0.05f, y1 - 0.11f })
                    Part(x, x + 0.06f, y, y + 0.06f, 0f, height - 0.06f, m.wood, false);
            }

            void Chair(float x, float y, float backSide)
            {
                Table(x, x + 0.45f, y, y + 0.45f, 0.46f);
                float back = backSide < 0f ? x : x + 0.39f;
                Part(back, back + 0.06f, y, y + 0.45f, 0.46f, 0.95f, m.wood);
            }

            // Kitchen: fridge, counter with a sink and stove, and cupboards on the wall.
            Part(5.95f, 6.6f, 4.75f, 5.45f, 0f, 1.8f, m.white);
            Part(5.93f, 5.95f, 5.33f, 5.37f, 0.8f, 1.5f, m.steel, false);
            Part(6.02f, 6.6f, 5.45f, 7.35f, 0f, 0.86f, m.wood);
            Part(5.98f, 6.6f, 5.45f, 7.37f, 0.86f, 0.9f, m.trim);
            Part(6.1f, 6.5f, 5.95f, 6.45f, 0.9f, 0.905f, m.steel, false);
            Part(6.45f, 6.5f, 6.18f, 6.22f, 0.9f, 1.15f, m.steel, false);
            foreach (float x in new[] { 6.08f, 6.34f })
            foreach (float y in new[] { 6.72f, 7.02f })
                Part(x, x + 0.18f, y, y + 0.18f, 0.9f, 0.915f, m.dark, false);
            Part(6.28f, 6.6f, 6.75f, 7.35f, 1.45f, 2.1f, m.wood);

            Table(4.0f, 4.8f, 6.55f, 7.75f, 0.75f);
            Chair(3.45f, 6.92f, -1f);
            Chair(4.9f, 6.92f, 1f);

            // Sofa facing the back windows, and a low table.
            Part(0.9f, 1.75f, 4.85f, 6.95f, 0.08f, 0.42f, m.fabric);
            Part(0.9f, 1.15f, 4.85f, 6.95f, 0.42f, 0.85f, m.fabric);
            Part(1.15f, 1.75f, 4.85f, 5.07f, 0.42f, 0.62f, m.fabric);
            Part(1.15f, 1.75f, 6.73f, 6.95f, 0.42f, 0.62f, m.fabric);
            Table(2.2f, 2.75f, 5.35f, 6.45f, 0.4f);

            // Bedroom: bed with its head to the back wall, a nightstand and a closet.
            Part(4.55f, 6.55f, 10.35f, 11.85f, 0.1f, 0.32f, m.wood);
            Part(4.58f, 6.5f, 10.38f, 11.82f, 0.32f, 0.52f, m.bedding);
            Part(4.57f, 5.75f, 10.36f, 11.84f, 0.5f, 0.55f, m.fabric, false);
            Part(6.5f, 6.6f, 10.35f, 11.85f, 0f, 0.95f, m.wood);
            Part(6.05f, 6.42f, 10.45f, 11.05f, 0.52f, 0.64f, m.white, false);
            Part(6.05f, 6.42f, 11.15f, 11.75f, 0.52f, 0.64f, m.white, false);
            Part(6.15f, 6.6f, 11.95f, 12.4f, 0f, 0.5f, m.wood);
            Part(2.35f, 2.95f, 11.1f, 12.65f, 0f, 2.0f, m.wood);
            Part(2.95f, 2.965f, 11.865f, 11.885f, 0.05f, 1.95f, m.dark, false);
            Part(2.95f, 2.975f, 11.78f, 11.81f, 0.9f, 1.15f, m.steel, false);
            Part(2.95f, 2.975f, 11.94f, 11.97f, 0.9f, 1.15f, m.steel, false);

            // Bathroom: shower, toilet, sink and mirror.
            Part(0.2f, 1.1f, 11.8f, 12.7f, 0f, 0.08f, m.white);
            // The glass runs a little into the tray and the wall, rather than ending exactly on them.
            Part(1.08f, 1.1f, 11.8f, 12.72f, 0.07f, 1.9f, m.glass);
            Part(0.24f, 0.28f, 12.2f, 12.3f, 1.8f, 1.95f, m.steel, false);
            Part(1.82f, 2.02f, 12.2f, 12.5f, 0f, 0.26f, m.white, false);
            Part(1.72f, 2.12f, 12.05f, 12.5f, 0.26f, 0.42f, m.white);
            Part(1.74f, 2.10f, 12.07f, 12.46f, 0.42f, 0.445f, m.trim, false);
            Part(1.67f, 2.17f, 12.5f, 12.7f, 0.35f, 0.8f, m.white);
            Part(0.4f, 0.55f, 9.87f, 10.03f, 0f, 0.74f, m.white, false);
            Part(0.2f, 0.68f, 9.65f, 10.25f, 0.74f, 0.88f, m.white);
            Part(0.2f, 0.22f, 9.7f, 10.2f, 1.1f, 1.8f, m.steel, false);
        }

        // ---------------------------------------------------------------- doors

        // Points are in the plan. The leaf lies in the doorway, hung at its hinge.
        static HouseDoor SwingDoor(Transform root, TileBuilder.Materials m, Material face, string name, string label,
            Vector2 hinge, Vector2 closed, Vector2 open)
        {
            const float thick = 0.05f;
            var door = new GameObject(name);
            door.transform.SetParent(root, false);
            door.transform.localPosition = Home.Local(hinge.x, hinge.y);

            var pivot = Home.Local(hinge.x, hinge.y);
            var along = Home.Local(closed.x, closed.y) - pivot;
            var swing = Home.Local(open.x, open.y) - pivot;
            float length = along.magnitude - 0.02f;
            along.Normalize();
            swing.Normalize();

            // A box from one corner to the other, given along the leaf, out toward where it opens, and up.
            Bounds Slab(float from, float to, float outFrom, float outTo, float bottom, float top)
            {
                var a = along * from + swing * outFrom + Vector3.up * bottom;
                var c = along * to + swing * outTo + Vector3.up * top;
                var bounds = new Bounds(a, Vector3.zero);
                bounds.Encapsulate(c);
                return bounds;
            }

            var boxes = new Boxes(door.transform, "Leaf");
            var leaf = Slab(0.01f, length + 0.01f, -thick, 0f, Floor + 0.005f, DoorHead - 0.01f);
            boxes.Local(leaf, _ => face, false);
            // The handles run a centimetre into the leaf, so they don't lie in the same plane as its glass faces.
            foreach (var (from, to) in new[] { (-thick - 0.05f, -thick + 0.01f), (-0.01f, 0.05f) })
                boxes.Local(Slab(length - 0.13f, length - 0.07f, from, to, Floor + 0.97f, Floor + 1.03f), _ => m.steel,
                    false);
            boxes.Finish();

            var collider = door.AddComponent<BoxCollider>();
            collider.center = leaf.center;
            collider.size = leaf.size;
            var part = door.AddComponent<HouseDoor>();
            part.label = label;
            part.openAngle = Vector3.SignedAngle(along, swing, Vector3.up);
            return part;
        }

        // ---------------------------------------------------------------- meshes

        /// <summary>Gathers boxes into one mesh per material, with a collider for each solid one.</summary>
        class Boxes
        {
            class Surface
            {
                public readonly List<Vector3> Vertices = new();
                public readonly List<int> Triangles = new();
            }

            readonly Transform parent;
            readonly string name;
            readonly Dictionary<Material, Surface> surfaces = new();
            GameObject solids;

            public Boxes(Transform parent, string name)
            {
                this.parent = parent;
                this.name = name;
            }

            /// <summary>A box given in the plan, from <paramref name="bottom"/> to <paramref name="top"/> metres up.</summary>
            public void Box(float x0, float x1, float y0, float y1, float bottom, float top,
                System.Func<Vector3, Material> face, bool solid)
            {
                var bounds = new Bounds(Home.Local(x0, y0, bottom), Vector3.zero);
                bounds.Encapsulate(Home.Local(x1, y1, top));
                Local(bounds, face, solid);
            }

            /// <summary>A level sheet given in the plan, seen from above.</summary>
            public void Flat(float x0, float x1, float y0, float y1, float up, Material material) =>
                Quad(Home.Local(x0, y1, up), Home.Local(x0, y0, up), Home.Local(x1, y0, up), Home.Local(x1, y1, up),
                    material);

            /// <summary>A box in the parent's space; <paramref name="face"/> picks each side's material by its normal.</summary>
            public void Local(Bounds box, System.Func<Vector3, Material> face, bool solid)
            {
                Vector3 c = box.center, e = box.extents;
                foreach (var normal in new[]
                         {
                             Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back,
                         })
                {
                    var across = Mathf.Abs(normal.y) > 0.5f ? Vector3.right : Vector3.Cross(Vector3.up, normal);
                    var upward = Vector3.Cross(normal, across);
                    var middle = c + Vector3.Scale(normal, e);
                    var a = Vector3.Scale(across, e);
                    var u = Vector3.Scale(upward, e);
                    Quad(middle - a - u, middle - a + u, middle + a + u, middle + a - u, face(normal), normal);
                }

                if (solid) Collide(box);
            }

            /// <summary>A collider given in the plan, with nothing to see.</summary>
            public void Solid(float x0, float x1, float y0, float y1, float bottom, float top)
            {
                var bounds = new Bounds(Home.Local(x0, y0, bottom), Vector3.zero);
                bounds.Encapsulate(Home.Local(x1, y1, top));
                Collide(bounds);
            }

            /// <summary>
            /// A shape with the same outline from <paramref name="y0"/> to <paramref name="y1"/> in the plan. The outline
            /// goes round a convex shape, as plan X and height.
            /// </summary>
            public void Prism(Vector2[] outline, float y0, float y1, System.Func<Vector3, Material> face)
            {
                Vector3 At(int i, float y) => Home.Local(outline[i].x, y, outline[i].y);
                var centre = Vector3.zero;
                for (int i = 0; i < outline.Length; i++) centre += (At(i, y0) + At(i, y1)) / (2f * outline.Length);

                for (int i = 0; i < outline.Length; i++)
                {
                    int j = (i + 1) % outline.Length;
                    Vector3 a = At(i, y0), c = At(j, y1);
                    var normal = Vector3.Cross(At(j, y0) - a, At(i, y1) - a).normalized;
                    if (Vector3.Dot(normal, (a + c) * 0.5f - centre) < 0f) normal = -normal;
                    Sheet(new[] { a, At(j, y0), c, At(i, y1) }, face(normal), normal);
                }
                foreach (float y in new[] { y0, y1 })
                {
                    var normal = (y == y0) == (y0 < y1) ? Vector3.forward : Vector3.back;
                    var end = new Vector3[outline.Length];
                    for (int i = 0; i < end.Length; i++) end[i] = At(i, y);
                    Sheet(end, face(normal), normal);
                }
            }

            void Collide(Bounds box)
            {
                if (solids == null)
                {
                    solids = new GameObject(name + " colliders");
                    solids.transform.SetParent(parent, false);
                }
                var collider = solids.AddComponent<BoxCollider>();
                collider.center = box.center;
                collider.size = box.size;
            }

            // Corners go round the face; it's wound to face along the normal (up, if none is given).
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material material, Vector3 normal = default) =>
                Sheet(new[] { a, b, c, d }, material, normal == default ? Vector3.up : normal);

            // A flat convex face, as a fan of triangles from its first corner.
            void Sheet(Vector3[] corners, Material material, Vector3 normal)
            {
                if (!surfaces.TryGetValue(material, out var surface)) surfaces[material] = surface = new Surface();
                int v = surface.Vertices.Count;
                surface.Vertices.AddRange(corners);
                for (int i = 1; i + 1 < corners.Length; i++)
                {
                    bool flip = Vector3.Dot(Vector3.Cross(corners[i] - corners[0], corners[i + 1] - corners[0]),
                        normal) < 0f;
                    surface.Triangles.Add(v);
                    surface.Triangles.Add(v + (flip ? i + 1 : i));
                    surface.Triangles.Add(v + (flip ? i : i + 1));
                }
            }

            public void Finish()
            {
                foreach (var pair in surfaces)
                {
                    var mesh = new Mesh { name = $"{name} {pair.Key.name}" };
                    mesh.SetVertices(pair.Value.Vertices);
                    mesh.SetTriangles(pair.Value.Triangles, 0);
                    // Faces share no vertices, so edges stay sharp.
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();

                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = pair.Key;
                    TileBuilder.SeeThrough(renderer);
                }
            }
        }
    }
}
