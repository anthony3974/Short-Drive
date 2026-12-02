using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using System.Reflection;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ShortDrive.Tests
{
    /// <summary>
    /// Looks at the roadside buildings the way a player would, and checks for flicker. Needs graphics; set SHOTS_DIR to
    /// keep the pictures (and the flicker maps, which show in red what changed between two pictures a hair apart).
    /// </summary>
    public class RenderChecks
    {
        WorldStreamer world;
        CarController car;
        Camera camera;
        readonly List<string> flickers = new();
        readonly List<string> overlaps = new();

        static string Shots => Environment.GetEnvironmentVariable("SHOTS_DIR");

        [TearDown]
        public void Restore() => Time.timeScale = 1f;

        // Set NO_SSAO=1 to take the ambient occlusion out of the pictures, to see how much of any flicker is its noise.
        static void ApplyEnvironment()
        {
            if (Environment.GetEnvironmentVariable("NO_SSAO") != "1") return;
            var field = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (field == null || asset == null) return;
            foreach (var data in (ScriptableRendererData[])field.GetValue(asset))
                foreach (var feature in data.rendererFeatures) feature.SetActive(false);
            Debug.Log("AMBIENT OCCLUSION OFF");
        }

        IEnumerator Load()
        {
            flickers.Clear();
            overlaps.Clear();
            ApplyEnvironment();
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            world = Object.FindFirstObjectByType<WorldStreamer>();
            car = world.car;
            camera = Camera.main;
            car.PlaceOnRoad(world, 0.0);
            yield return Seconds(1f);
            world.walker.GetIn();
            yield return Seconds(0.5f);
            // The first picture of a session comes out dark, before the sky's light is set up.
            DriveTests.Shot(Shots, "warm-up");
            yield return null;
        }

        static IEnumerator Seconds(float seconds)
        {
            float until = Time.fixedTime + seconds;
            while (Time.fixedTime < until) yield return new WaitForFixedUpdate();
        }

        /// <summary>The size of a roadside building, read back from the pieces it's made of.</summary>
        class Plan
        {
            public Transform Root;
            public float Width, Depth, Height, Door;
            public WorldShape.BuildingKind Kind;

            public Vector3 At(float x, float y, float z) => Root.TransformPoint(new Vector3(x, y, z));
        }

        // Takes the car to a building and waits for the land round it to be built.
        IEnumerator GoTo(long index, Action<Plan> found)
        {
            var b = world.Shape.BuildingAt(index);
            car.PlaceOnRoad(world, b.Z);
            Transform root = null;
            for (int i = 0; i < 40 && root == null; i++)
            {
                yield return Seconds(0.25f);
                var go = GameObject.Find($"Building {index}");
                if (go != null) root = go.transform;
            }
            yield return Seconds(1f);
            Assert.That(root, Is.Not.Null, $"Building {index} was never built.");

            var plan = new Plan { Root = root, Kind = b.Kind };
            foreach (Transform piece in root)
            {
                var at = piece.localPosition;
                var size = piece.localScale;
                if (piece.name == "Back" && Mathf.Abs(size.x - 0.24f) < 0.001f) plan.Depth = 2f * at.x + 0.24f;
                if (piece.name == "Left" && Mathf.Abs(size.z - 0.24f) < 0.001f) plan.Width = -2f * at.z + 0.24f;
                if (piece.name == "Roof") plan.Height = at.y - 0.15f;
                if (piece.name == "Front" && Mathf.Abs(size.z - 1.3f) < 0.001f &&
                    Mathf.Abs(at.y - size.y / 2f - 2.25f) < 0.01f) plan.Door = at.z;
            }
            found(plan);
        }

        void Look(Plan plan, Vector3 from, Vector3 to, float lens = 62f)
        {
            camera.fieldOfView = lens;
            camera.nearClipPlane = 0.08f;
            camera.transform.position = plan.At(from.x, from.y, from.z);
            camera.transform.LookAt(plan.At(to.x, to.y, to.z), Vector3.up);
        }

        // Saves the picture, then takes it again a hair to the side with a different near plane. Surfaces that fight over
        // the same depth, or flicker with the angle, come out different; steady ones don't.
        void Take(string name)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var a = DriveTests.Capture();
            var position = camera.transform.position;
            camera.transform.position += camera.transform.right * 0.0004f;
            camera.nearClipPlane = 0.09f;
            var b = DriveTests.Capture();
            camera.transform.position = position;
            camera.nearClipPlane = 0.08f;

            int count = Flicker(a.GetPixels32(), b.GetPixels32(), out var map);
            Debug.Log($"FLICKER {name}: {count} pixels");
            if (count > 200) flickers.Add($"{name} ({count})");
            if (!string.IsNullOrEmpty(Shots))
            {
                Directory.CreateDirectory(Shots);
                File.WriteAllBytes(Path.Combine(Shots, name + ".png"), a.EncodeToPNG());
                if (count > 0)
                {
                    var picture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                    picture.SetPixels32(map);
                    File.WriteAllBytes(Path.Combine(Shots, name + "-flicker.png"), picture.EncodeToPNG());
                    Object.Destroy(picture);
                }
            }
            Object.Destroy(a);
            Object.Destroy(b);
        }

        // Counts pixels that differ a lot from the other picture and sit in a patch of others like them (an edge, which
        // moves by a fraction of a pixel, is a thin line and doesn't count). The map shows them in red.
        static int Flicker(Color32[] a, Color32[] b, out Color32[] map)
        {
            const int w = 1920, h = 1080, reach = 4;
            var hit = new bool[w * h];
            for (int i = 0; i < hit.Length; i++)
                hit[i] = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)) > 24;

            // Running totals, to count a patch in one step.
            var total = new int[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
            {
                int row = 0;
                for (int x = 0; x < w; x++)
                {
                    if (hit[y * w + x]) row++;
                    total[(y + 1) * (w + 1) + x + 1] = total[y * (w + 1) + x + 1] + row;
                }
            }
            int Patch(int x, int y)
            {
                int x0 = Mathf.Max(0, x - reach), x1 = Mathf.Min(w, x + reach + 1);
                int y0 = Mathf.Max(0, y - reach), y1 = Mathf.Min(h, y + reach + 1);
                return total[y1 * (w + 1) + x1] - total[y0 * (w + 1) + x1] - total[y1 * (w + 1) + x0] +
                       total[y0 * (w + 1) + x0];
            }

            map = new Color32[w * h];
            int count = 0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                var grey = (byte)((a[i].r + a[i].g + a[i].b) / 6);
                map[i] = new Color32(grey, grey, grey, 255);
                if (!hit[i] || Patch(x, y) < 20) continue;
                map[i] = new Color32(255, 0, 0, 255);
                count++;
            }
            return count;
        }

        // The first few buildings of each kind along the road.
        List<long> Sample(WorldShape.BuildingKind kind, int count)
        {
            var found = new List<long>();
            for (long k = 1; k < 400 && found.Count < count; k++)
                if (world.Shape.BuildingAt(k).Kind == kind) found.Add(k);
            return found;
        }

        // Two box faces in the same plane, facing the same way (or either one see-through, so drawn from both sides), that
        // overlap, are drawn in the same place and fight over it: a pattern that crawls when the camera moves.
        static List<string> Coplanar(Transform root)
        {
            var boxes = new List<(string name, Bounds box, bool glass)>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null || filter.sharedMesh.name != "Cube") continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                boxes.Add((filter.name, renderer.bounds, renderer.sharedMaterial.renderQueue >= (int)RenderQueue.Transparent));
            }

            const float same = 0.0015f, least = 0.008f;
            var found = new List<string>();
            for (int i = 0; i < boxes.Count; i++)
            for (int j = i + 1; j < boxes.Count; j++)
            for (int axis = 0; axis < 3; axis++)
            {
                var a = boxes[i];
                var b = boxes[j];
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                // Overlapping by at least a centimetre each way, and 4 square cm in all; a thinner sliver can't be seen.
                float across = Mathf.Min(a.box.max[u], b.box.max[u]) - Mathf.Max(a.box.min[u], b.box.min[u]);
                float up = Mathf.Min(a.box.max[v], b.box.max[v]) - Mathf.Max(a.box.min[v], b.box.min[v]);
                if (across < least || up < least || across * up < 0.0004f) continue;
                foreach (bool facingA in new[] { false, true })
                foreach (bool facingB in new[] { false, true })
                {
                    float planeA = facingA ? a.box.max[axis] : a.box.min[axis];
                    float planeB = facingB ? b.box.max[axis] : b.box.min[axis];
                    if (Mathf.Abs(planeA - planeB) > same) continue;
                    if (facingA != facingB && !a.glass && !b.glass) continue;
                    // Faces looking the same way that are buried inside a third box are never seen.
                    if (facingA == facingB)
                    {
                        var at = default(Vector3);
                        at[axis] = planeA + (facingA ? 0.004f : -0.004f);
                        at[u] = (Mathf.Max(a.box.min[u], b.box.min[u]) + Mathf.Min(a.box.max[u], b.box.max[u])) / 2f;
                        at[v] = (Mathf.Max(a.box.min[v], b.box.min[v]) + Mathf.Min(a.box.max[v], b.box.max[v])) / 2f;
                        bool buried = false;
                        for (int k = 0; k < boxes.Count && !buried; k++)
                            buried = k != i && k != j && boxes[k].box.Contains(at);
                        if (buried) continue;
                    }
                    found.Add($"{a.name} and {b.name}, {(facingA == facingB ? "same way" : "back to back")} at {planeA:0.000} on axis {axis}");
                }
            }
            return found;
        }

        void Outside(Plan plan, string name)
        {
            Look(plan, new Vector3(-plan.Depth / 2f - 9f, 1.7f, plan.Door + 4f), new Vector3(0f, 1.4f, plan.Door - 0.5f), 60f);
            Take($"{name}-out");
            Look(plan, new Vector3(plan.Depth / 2f + 8f, 2.2f, plan.Width / 2f + 7f), new Vector3(-1f, 1.2f, 0f), 60f);
            Take($"{name}-back");
        }

        void Inside(Plan plan, string name)
        {
            // From the doorway, and from the middle of the room looking back at it.
            Look(plan, new Vector3(-plan.Depth / 2f - 0.2f, 1.6f, plan.Door), new Vector3(plan.Depth / 2f, 1.0f, 0f), 70f);
            Take($"{name}-in");
            // The back wall is lined with shelves, so the camera stays out of them.
            Look(plan, new Vector3(plan.Depth / 2f - 1.4f, 1.6f, -plan.Width / 2f + 1.0f),
                new Vector3(-plan.Depth / 2f + 1.5f, 1.0f, plan.Width / 4f), 70f);
            Take($"{name}-in2");
            Look(plan, new Vector3(plan.Depth / 2f - 1.4f, 1.6f, plan.Width / 2f - 1.0f),
                new Vector3(-plan.Depth / 2f + 1.5f, 1.0f, -plan.Width / 4f), 70f);
            Take($"{name}-in3");
        }

        void Counter(Plan plan, string name)
        {
            float x = -plan.Depth / 2f;
            Look(plan, new Vector3(x + 0.35f, 1.7f, 1.0f), new Vector3(x + 1.6f, 1.0f, 0f), 60f);
            Take($"{name}-register");
            Look(plan, new Vector3(x + 0.75f, 1.45f, 0.15f), new Vector3(x + 1.6f, 1.05f, 0f), 50f);
            Take($"{name}-register-close");
        }

        void Shelves(Plan plan, string name)
        {
            float x = plan.Depth / 2f - 0.24f;
            Look(plan, new Vector3(x - 2.2f, 1.6f, 0f), new Vector3(x, 1.0f, 0f), 62f);
            Take($"{name}-shelves");
            Look(plan, new Vector3(x - 1.3f, 1.3f, -1.5f), new Vector3(x - 0.2f, 0.9f, -2.2f), 55f);
            Take($"{name}-shelves-close");
        }

        void Restroom(Plan plan, string name)
        {
            float x1 = plan.Depth / 2f - 0.24f, z1 = plan.Width / 2f - 0.24f;
            // The sink and mirror, from three angles.
            Look(plan, new Vector3(x1 - 1.2f, 1.5f, z1 - 1.7f), new Vector3(x1, 1.3f, z1 - 0.5f), 62f);
            Take($"{name}-sink-a");
            Look(plan, new Vector3(x1 - 0.8f, 1.4f, z1 - 1.0f), new Vector3(x1, 1.0f, z1 - 0.5f), 70f);
            Take($"{name}-sink-b");
            Look(plan, new Vector3(x1 - 0.9f, 1.9f, z1 - 0.2f), new Vector3(x1, 0.8f, z1 - 0.6f), 70f);
            Take($"{name}-sink-c");
            Look(plan, new Vector3(x1 - 1.0f, 1.5f, z1 - 2.0f), new Vector3(x1, 0.4f, z1 - 1.6f), 70f);
            Take($"{name}-toilet");
        }

        [UnityTest]
        public IEnumerator BuildingsLookFullAndDontFlicker()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs graphics.");
            yield return Load();

            foreach (var (kind, count) in new[]
                     {
                         (WorldShape.BuildingKind.GasStation, 2), (WorldShape.BuildingKind.Shop, 3),
                         (WorldShape.BuildingKind.Plain, 3),
                     })
            foreach (long k in Sample(kind, count))
            {
                Plan plan = null;
                yield return GoTo(k, p => plan = p);
                string name = $"{kind.ToString().ToLowerInvariant()}-{k}";
                foreach (var clash in Coplanar(plan.Root)) overlaps.Add($"{name}: {clash}");
                Outside(plan, name);
                Inside(plan, name);
                if (kind != WorldShape.BuildingKind.Plain) Counter(plan, name);
                if (kind == WorldShape.BuildingKind.Shop) Shelves(plan, name);
                if (kind == WorldShape.BuildingKind.GasStation) Restroom(plan, name);
            }

            foreach (var clash in overlaps) Debug.Log("OVERLAP " + clash);
            Assert.That(overlaps, Is.Empty, "Faces sharing a surface:\n" + string.Join("\n", overlaps));
            Assert.That(flickers, Is.Empty, "Flickering in: " + string.Join(", ", flickers));
        }

        [UnityTest]
        public IEnumerator HouseLooksRightAndDoesntFlicker()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs graphics.");
            yield return Load();
            car.PlaceOnRoad(world, 0.0);
            yield return Seconds(2f);
            var home = world.Home;
            Assert.That(home.gameObject.activeInHierarchy, "The home is built near the start.");
            foreach (var door in home.Doors) door.Open();
            yield return Seconds(2.2f);

            void View(string name, float x, float y, float up, Vector3 to, float lens = 70f)
            {
                camera.fieldOfView = lens;
                camera.nearClipPlane = 0.08f;
                camera.transform.position = home.Point(x, y, Home.FloorHeight + up);
                camera.transform.LookAt(home.Point(to.x, to.y, Home.FloorHeight + to.z), Vector3.up);
                Take(name);
            }

            View("home-mirror", 1.5f, 11.0f, 1.65f, new Vector3(0.3f, 9.95f, 1.5f));
            View("home-sink", 1.2f, 10.6f, 1.5f, new Vector3(0.3f, 10.0f, 0.9f));
            View("home-shower", 1.8f, 10.2f, 1.65f, new Vector3(0.9f, 12.0f, 1.0f));
            View("home-toilet", 1.0f, 11.2f, 1.65f, new Vector3(1.9f, 12.3f, 0.4f));
            View("home-kitchen", 3.5f, 5.2f, 1.65f, new Vector3(6.3f, 6.2f, 0.9f));
            View("home-living", 5.6f, 9.0f, 1.65f, new Vector3(1.2f, 5.6f, 0.6f));
            View("home-bedroom", 2.75f, 9.95f, 1.65f, new Vector3(5.8f, 11.9f, 0.5f));
            View("home-garage", 5.9f, 4.0f, 1.65f, new Vector3(1.5f, 0.6f, 0.7f));
            View("home-shelves", 0.7f, 1.0f, 1.65f, new Vector3(4.5f, -1.4f, 0.9f));

            Assert.That(flickers, Is.Empty, "Flickering in: " + string.Join(", ", flickers));
        }

        // How bright the sky is, just above the road ahead, from 0 to 1.
        static float Sky(Texture2D picture)
        {
            var pixels = picture.GetPixels(760, 1080 - 260, 400, 160);
            float total = 0f;
            foreach (var pixel in pixels) total += (pixel.r + pixel.g + pixel.b) / 3f;
            return total / pixels.Length;
        }

        [UnityTest]
        public IEnumerator DrivingViewsAreClear()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs graphics.");
            yield return Load();
            car.PlaceOnRoad(world, 300.0);
            yield return Seconds(2.5f);
            var view = Object.FindFirstObjectByType<DriveCamera>();
            var glass = car.GetComponent<CarGlass>();
            Assert.That(glass, Is.Not.Null, "The car has tinted windows to clear.");

            // Up the road from the driver's seat, through the windscreen.
            if (!view.DriverView) view.Toggle();
            yield return null;
            yield return null;
            Assert.That(glass.Clear, "The windows are clear from the driver's seat.");
            DriveTests.Shot(Shots, "view-driver");
            var clearPicture = DriveTests.Capture();
            glass.Clear = false;
            var tintedPicture = DriveTests.Capture();
            glass.Clear = true;
            float clear = Sky(clearPicture), tinted = Sky(tintedPicture);
            Debug.Log($"SKY clear {clear:0.000}, tinted {tinted:0.000}");
            Object.Destroy(clearPicture);
            Object.Destroy(tintedPicture);
            Assert.That(clear, Is.GreaterThan(tinted + 0.02f), "Tinted glass would dim and grey the sky; the clear one doesn't.");

            // From behind the car, the windows are tinted again.
            view.Toggle();
            yield return null;
            yield return null;
            Assert.That(glass.Clear, Is.False);
            DriveTests.Shot(Shots, "view-chase");
        }
    }
}
