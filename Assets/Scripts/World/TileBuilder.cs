using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// Builds one square of land (ground, rocks, cacti, scrub and any building on it) or one stretch of road, with
    /// vertices relative to the object's own corner so they stay precise far from the start.
    /// </summary>
    public class TileBuilder
    {
        public const float Size = 96f;
        public const int Cells = 32;                // 3 m grid; the road stretch uses the same rows, so they match
        const float Step = Size / Cells;
        const float SandRepeat = 8f;                // metres per texture repeat; divides Size
        const float RoadRepeat = 12f;               // divides Size
        const float RoadLift = 0.03f;

        [Serializable]
        public struct Materials
        {
            public Material sand, road, rock, cactus, scrub, wall, roof, door;
            [Header("The house")]
            public Material plaster, plasterShade, ceiling, floor, tile, concrete, trim, glass, wood, fabric,
                bedding, white, steel, dark;
        }

        readonly WorldShape shape;
        readonly WorldSettings settings;
        readonly Materials materials;

        public TileBuilder(WorldShape shape, WorldSettings settings, Materials materials)
        {
            this.shape = shape;
            this.settings = settings;
            this.materials = materials;
        }

        public GameObject BuildLand(int ix, int iz, Transform parent)
        {
            var tile = new GameObject($"Land {ix},{iz}");
            tile.transform.SetParent(parent, false);
            double x0 = ix * (double)Size, z0 = iz * (double)Size;

            var ground = BuildGround(x0, z0);
            tile.AddComponent<MeshFilter>().sharedMesh = ground;
            tile.AddComponent<MeshRenderer>().sharedMaterial = materials.sand;
            tile.AddComponent<MeshCollider>().sharedMesh = ground;

            AddScenery(tile, ix, iz, x0, z0);
            AddBuildings(tile, x0, z0);
            return tile;
        }

        Mesh BuildGround(double x0, double z0)
        {
            // One extra ring of heights round the tile, so normals match across tile edges.
            const int wide = Cells + 3;
            var heights = new float[wide * wide];
            for (int j = 0; j < wide; j++)
            for (int i = 0; i < wide; i++)
                heights[j * wide + i] = shape.Height(x0 + (i - 1) * Step, z0 + (j - 1) * Step);

            const int n = Cells + 1;
            var vertices = new Vector3[n * n];
            var normals = new Vector3[n * n];
            var uvs = new Vector2[n * n];
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int v = j * n + i, h = (j + 1) * wide + i + 1;
                vertices[v] = new Vector3(i * Step, heights[h], j * Step);
                normals[v] = new Vector3(heights[h - 1] - heights[h + 1], 2f * Step,
                    heights[h - wide] - heights[h + wide]).normalized;
                uvs[v] = new Vector2(i * Step / SandRepeat, j * Step / SandRepeat);
            }

            var triangles = new int[Cells * Cells * 6];
            int t = 0;
            for (int j = 0; j < Cells; j++)
            for (int i = 0; i < Cells; i++)
            {
                int v = j * n + i;
                triangles[t++] = v; triangles[t++] = v + n; triangles[t++] = v + 1;
                triangles[t++] = v + 1; triangles[t++] = v + n; triangles[t++] = v + n + 1;
            }

            var mesh = new Mesh { name = "Ground" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The road across one row of tiles. originX is where the object goes, in world X.</summary>
        public GameObject BuildRoad(int iz, Transform parent, out double originX)
        {
            double z0 = iz * (double)Size;
            originX = shape.RoadX(z0);

            const int rows = Cells + 1;
            var vertices = new Vector3[rows * 2];
            var normals = new Vector3[rows * 2];
            var uvs = new Vector2[rows * 2];
            var triangles = new int[Cells * 6];
            for (int j = 0; j < rows; j++)
            {
                double z = z0 + j * Step;
                double slope = shape.RoadSlope(z);
                double half = shape.HalfRoad * Math.Sqrt(1.0 + slope * slope);
                float middle = (float)(shape.RoadX(z) - originX);
                float y = shape.RoadHeight(z) + RoadLift;
                float rise = shape.RoadHeight(z + 0.5) - shape.RoadHeight(z - 0.5);
                for (int side = 0; side < 2; side++)
                {
                    int v = j * 2 + side;
                    vertices[v] = new Vector3(middle + (float)(side == 0 ? -half : half), y, j * Step);
                    normals[v] = new Vector3(0f, 1f, -rise).normalized;
                    uvs[v] = new Vector2(side, j * Step / RoadRepeat);
                }
                if (j == Cells) continue;
                int a = j * 2, t = j * 6;
                triangles[t] = a; triangles[t + 1] = a + 2; triangles[t + 2] = a + 1;
                triangles[t + 3] = a + 1; triangles[t + 4] = a + 2; triangles[t + 5] = a + 3;
            }

            var mesh = new Mesh { name = "Road" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            var road = new GameObject($"Road {iz}");
            road.transform.SetParent(parent, false);
            road.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = road.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = materials.road;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return road;
        }

        // ---------------------------------------------------------------- scenery

        void AddScenery(GameObject tile, int ix, int iz, double x0, double z0)
        {
            var random = new System.Random(unchecked((int)Noise.Hash(settings.seed + 51, ix, iz)));
            var rocks = new Shapes();
            var cacti = new Shapes();
            var scrub = new Shapes();

            // Every spot is drawn from the random stream whether or not it's used, so one setting doesn't move the rest.
            bool Spot(float clearance, out Vector3 at)
            {
                float x = Range(random, 0f, Size), z = Range(random, 0f, Size);
                double wx = x0 + x, wz = z0 + z;
                at = new Vector3(x, 0f, z);
                if (shape.RoadDistance(wx, wz) < shape.HalfRoad + clearance) return false;
                var b = shape.BuildingNear(wz);
                double dx = wx - b.X, dz = wz - b.Z;
                if (dx * dx + dz * dz < WorldShape.PadRadius * WorldShape.PadRadius) return false;
                // Nothing grows on the home's driveway.
                if (b.Index == 0 && HomeBuilder.NearDriveway((float)dx + Home.Depth * 0.5f, Home.Middle - (float)dz, 1f))
                    return false;
                at.y = shape.Height(wx, wz);
                return true;
            }

            for (int i = 0; i < settings.rocks; i++)
            {
                bool ok = Spot(5f, out var at);
                float size = Range(random, 0.3f, 1f);
                size = 0.4f + 2.4f * size * size * size;
                float yaw = Range(random, 0f, 360f);
                int shapeSeed = random.Next();
                if (!ok) continue;
                rocks.Rock(at, size, yaw, new System.Random(shapeSeed));
                if (size > 0.9f) AddCollider(tile, at + Vector3.up * size * 0.25f, new Vector3(size, size * 0.6f, size));
            }

            for (int i = 0; i < settings.cacti; i++)
            {
                bool ok = Spot(5f, out var at);
                float height = Range(random, 1.8f, 4.5f);
                float yaw = Range(random, 0f, 360f);
                int arms = 1 + random.Next(2);   // at least one arm
                if (!ok) continue;
                cacti.Cactus(at, height, yaw, arms);
                AddCollider(tile, at + Vector3.up * height * 0.5f, new Vector3(0.45f, height, 0.45f));
            }

            for (int i = 0; i < settings.scrub; i++)
            {
                bool ok = Spot(2f, out var at);
                float size = Range(random, 0.25f, 0.8f);
                float yaw = Range(random, 0f, 360f);
                if (ok) scrub.Scrub(at, size, yaw);
            }

            rocks.Attach(tile.transform, "Rocks", materials.rock, true);
            cacti.Attach(tile.transform, "Cacti", materials.cactus, true);
            scrub.Attach(tile.transform, "Scrub", materials.scrub, false);
        }

        static void AddCollider(GameObject tile, Vector3 center, Vector3 size)
        {
            var box = tile.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        // Random buildings you can walk into, made by RoadsideBuilding. The home is made by HomeBuilder.
        void AddBuildings(GameObject tile, double x0, double z0)
        {
            var near = shape.BuildingNear(z0 + Size * 0.5);
            for (long k = near.Index - 1; k <= near.Index + 1; k++)
            {
                var b = shape.BuildingAt(k);
                if (k == 0 || b.X < x0 || b.X >= x0 + Size || b.Z < z0 || b.Z >= z0 + Size) continue;

                var random = new System.Random(unchecked((int)Noise.Hash(settings.seed + 61, k)));
                var root = new GameObject($"Building {k}").transform;
                root.SetParent(tile.transform, false);
                root.localPosition = new Vector3((float)(b.X - x0), shape.RoadHeight(b.Z), (float)(b.Z - z0));
                // Local -X faces the road.
                root.localRotation = Quaternion.Euler(0f, b.Side > 0 ? 0f : 180f, 0f);
                RoadsideBuilding.Build(root, random, materials, b.Kind, k);
            }
        }

        internal static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material material,
            bool solid)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = center;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!solid) UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
            return box;
        }

        /// <summary>
        /// Makes a see-through surface (glass) cast no shadow and take none. A thin pane lit through the sun's shadow map
        /// shows stripes that crawl as the camera moves.
        /// </summary>
        internal static void SeeThrough(Renderer renderer)
        {
            var material = renderer.sharedMaterial;
            if (material == null || material.renderQueue < (int)UnityEngine.Rendering.RenderQueue.Transparent) return;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        static float Range(System.Random random, float min, float max) =>
            min + (float)random.NextDouble() * (max - min);

        /// <summary>Flat-shaded low-poly shapes gathered into one mesh per material per tile.</summary>
        class Shapes
        {
            readonly List<Vector3> vertices = new();
            readonly List<int> triangles = new();

            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                int v = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
            }

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Triangle(a, b, c);
                Triangle(a, c, d);
            }

            // A squashed octahedron with its corners pushed about.
            public void Rock(Vector3 at, float size, float yaw, System.Random random)
            {
                var turn = Quaternion.Euler(0f, yaw, 0f);
                Vector3 Corner(float x, float y, float z) => at + turn * (size * 0.6f * new Vector3(
                    x * Range(random, 0.6f, 1.3f) + Range(random, -0.2f, 0.2f),
                    y * Range(random, 0.5f, 1f),
                    z * Range(random, 0.6f, 1.3f) + Range(random, -0.2f, 0.2f)));

                var top = Corner(0f, 0.9f, 0f);
                var bottom = Corner(0f, -0.4f, 0f);
                var ring = new[]
                {
                    Corner(1f, 0.15f, 0f), Corner(0.5f, 0.35f, -0.8f), Corner(-0.6f, 0.2f, -0.7f),
                    Corner(-1f, 0.1f, 0.1f), Corner(-0.4f, 0.4f, 0.8f), Corner(0.6f, 0.15f, 0.75f),
                };
                for (int i = 0; i < ring.Length; i++)
                {
                    var a = ring[i];
                    var b = ring[(i + 1) % ring.Length];
                    Triangle(top, a, b);
                    Triangle(bottom, b, a);
                }
            }

            public void Cactus(Vector3 at, float height, float yaw, int arms)
            {
                var turn = Quaternion.Euler(0f, yaw, 0f);
                Post(at, turn, new Vector3(0f, -0.2f, 0f), new Vector3(0f, height, 0f), 0.22f);
                for (int i = 0; i < arms; i++)
                {
                    float side = i == 0 ? 1f : -1f;
                    float from = height * (i == 0 ? 0.42f : 0.58f);
                    var elbow = new Vector3(side * 0.62f, from, 0f);
                    Post(at, turn, new Vector3(0f, from, 0f), elbow, 0.13f);
                    Post(at, turn, elbow + Vector3.down * 0.13f, elbow + Vector3.up * height * 0.3f, 0.13f);
                }
            }

            // A five-sided post from one point to another.
            void Post(Vector3 at, Quaternion turn, Vector3 from, Vector3 to, float radius)
            {
                var along = (to - from).normalized;
                var right = Vector3.Cross(along, Mathf.Abs(along.z) < 0.9f ? Vector3.forward : Vector3.up).normalized;
                var forward = Vector3.Cross(right, along);
                const int sides = 5;
                var tip = at + turn * (to + along * radius * 0.8f);
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                    var p = (right * Mathf.Cos(a) + forward * Mathf.Sin(a)) * radius;
                    var q = (right * Mathf.Cos(b) + forward * Mathf.Sin(b)) * radius;
                    var low = at + turn * (from + p);
                    var lowNext = at + turn * (from + q);
                    var high = at + turn * (to + p);
                    var highNext = at + turn * (to + q);
                    Quad(low, high, highNext, lowNext);
                    Triangle(high, tip, highNext);
                }
            }

            // A clump of thin leaning blades, seen from both sides.
            public void Scrub(Vector3 at, float size, float yaw)
            {
                for (int i = 0; i < 7; i++)
                {
                    var turn = Quaternion.Euler(0f, yaw + i * 51.4f, 0f);
                    var left = at + turn * new Vector3(-0.18f * size, -0.05f, 0.1f * size);
                    var right = at + turn * new Vector3(0.18f * size, -0.05f, 0.1f * size);
                    var tip = at + turn * new Vector3(0f, size * (0.6f + 0.07f * i), 0.5f * size);
                    Triangle(left, tip, right);
                    Triangle(right, tip, left);
                }
            }

            public void Attach(Transform parent, string name, Material material, bool castShadows)
            {
                if (vertices.Count == 0) return;
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                if (!castShadows) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
    }
}
