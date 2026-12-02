using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ShortDrive.EditorTools
{
    /// <summary>
    /// Makes the textures, materials, world settings, car, player and the Drive scene from code. Safe to run again: it rebuilds
    /// the scene and materials but keeps WorldSettings.asset, where the world is tuned.
    /// </summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Drive.unity";
        const string SettingsPath = "Assets/World/WorldSettings.asset";
        const string TextureFolder = "Assets/World/Textures";
        const string WorldMaterialFolder = "Assets/World/Materials";
        const string CarModel = "Assets/Car/Models/Car.fbx";
        const string CarMaterialFolder = "Assets/Car/Materials";

        static readonly Color Haze = new(0.80f, 0.74f, 0.66f);

        [MenuItem("Short Drive/Set Up Project")]
        public static void Run()
        {
            foreach (var folder in new[] { "Assets/Scenes", TextureFolder, WorldMaterialFolder, CarMaterialFolder })
                Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            // A new scene first: opening one later would unload the assets loaded here.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var materials = WorldMaterials();
            var settings = AssetDatabase.LoadAssetAtPath<WorldSettings>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<WorldSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }

            ImportCar(CarMaterials());
            BuildScene(scene, settings, materials);
            AndroidBuild.ApplySettings();
            AssetDatabase.SaveAssets();
            Debug.Log("Short Drive: project set up. Open " + ScenePath + " and press Play.");
        }

        // ---------------------------------------------------------------- materials

        static Material Lit(string path, Color colour, float smoothness, Texture2D texture = null, float metallic = 0f)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            material.SetTexture("_BaseMap", texture);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static TileBuilder.Materials WorldMaterials()
        {
            Material M(string name, Color colour, float smoothness = 0.05f, Texture2D texture = null) =>
                Lit($"{WorldMaterialFolder}/{name}.mat", colour, smoothness, texture);

            return new TileBuilder.Materials
            {
                sand = M("Sand", Color.white, 0.02f, Sand()),
                road = M("Road", Color.white, 0.12f, Road()),
                rock = M("Rock", new Color(0.50f, 0.37f, 0.28f)),
                cactus = M("Cactus", new Color(0.27f, 0.42f, 0.22f)),
                scrub = M("Scrub", new Color(0.50f, 0.46f, 0.25f)),
                wall = M("Wall", new Color(0.82f, 0.72f, 0.56f)),
                roof = M("Roof", new Color(0.42f, 0.22f, 0.16f)),
                door = Indoors(M("Door", new Color(0.36f, 0.22f, 0.14f), 0.2f), 0.12f),
                plaster = Indoors(M("Plaster", new Color(0.90f, 0.86f, 0.77f))),
                plasterShade = Indoors(M("PlasterShade", new Color(0.82f, 0.78f, 0.70f))),
                // Only the dim light from the ground reaches a ceiling, so it glows a little.
                ceiling = Glowing(M("Ceiling", new Color(0.90f, 0.88f, 0.83f)), new Color(0.16f, 0.15f, 0.13f)),
                floor = Indoors(M("Floor", new Color(0.58f, 0.40f, 0.25f), 0.2f)),
                tile = Indoors(M("Tile", new Color(0.60f, 0.72f, 0.76f), 0.4f)),
                concrete = M("Concrete", new Color(0.56f, 0.54f, 0.50f)),
                trim = M("Trim", new Color(0.93f, 0.91f, 0.86f), 0.2f),
                glass = Transparent(M("WindowGlass", new Color(0.55f, 0.72f, 0.80f, 0.10f), 0.55f)),
                wood = Indoors(M("Wood", new Color(0.48f, 0.30f, 0.17f), 0.25f)),
                fabric = Indoors(M("Fabric", new Color(0.25f, 0.45f, 0.50f))),
                bedding = Indoors(M("Bedding", new Color(0.82f, 0.76f, 0.66f))),
                white = Indoors(M("White", new Color(0.90f, 0.91f, 0.92f), 0.5f)),
                steel = M("Steel", new Color(0.62f, 0.64f, 0.67f), 0.6f),
                dark = M("Dark", new Color(0.09f, 0.09f, 0.10f), 0.3f),
            };
        }

        // There are no lamps, and only dim light reaches indoors, so things there glow faintly in their own colour.
        static Material Indoors(Material material, float glow = 0.2f) =>
            Glowing(material, material.GetColor("_BaseColor") * glow);

        static Material Glowing(Material material, Color glow)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", glow);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return material;
        }

        // See-through on both sides, without casting a shadow.
        static Material Transparent(Material material)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetShaderPassEnabled("ShadowCaster", false);
            return material;
        }

        static Texture2D Sand()
        {
            const int size = 512;
            return Texture("Sand", size, size, (x, y) =>
            {
                float u = (float)x / size, v = (float)y / size;
                float soft = Tiled(1, u, v, 4) * 0.5f + Tiled(2, u, v, 16) * 0.35f;
                float grain = Tiled(3, u, v, 128);
                float shade = 1f + soft * 0.07f + grain * 0.09f;
                var colour = new Color(0.76f, 0.58f, 0.39f) * shade;
                // Small stones.
                if (Tiled(4, u, v, 96) > 0.62f) colour *= 0.82f;
                return colour;
            });
        }

        // Across the texture is across the road; up it is 12 m of road.
        static Texture2D Road()
        {
            const int width = 256, length = 512;
            return Texture("Road", width, length, (x, y) =>
            {
                float u = (x + 0.5f) / width, v = (y + 0.5f) / length;
                float grain = Tiled(5, u, v, 128) * 0.14f + Tiled(6, u, v, 12) * 0.08f;
                var colour = new Color(0.20f, 0.19f, 0.19f) * (1f + grain);
                float worn = 0.85f + Tiled(7, u, v, 48) * 0.15f;
                if (Mathf.Abs(u - 0.5f) < 0.009f && v < 0.42f)
                    colour = Color.Lerp(colour, new Color(0.90f, 0.68f, 0.12f), worn);
                if (Mathf.Abs(u - 0.06f) < 0.007f || Mathf.Abs(u - 0.94f) < 0.007f)
                    colour = Color.Lerp(colour, new Color(0.85f, 0.83f, 0.76f), worn);
                // Sand blown over the edges.
                float edge = Mathf.Max(0f, Mathf.Abs(u - 0.5f) - 0.455f) / 0.045f;
                if (edge > 0f)
                    colour = Color.Lerp(colour, new Color(0.70f, 0.54f, 0.37f),
                        Mathf.Clamp01(edge + Tiled(8, u, v, 40) * 0.5f));
                return colour;
            });
        }

        // Smooth noise that repeats over the texture: `cells` lattice cells across it.
        static float Tiled(int seed, float u, float v, int cells)
        {
            float x = u * cells, y = v * cells;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float tx = x - x0, ty = y - y0;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float At(int i, int j) =>
                Noise.Hash(seed, ((i % cells) + cells) % cells, ((j % cells) + cells) % cells) /
                (float)uint.MaxValue * 2f - 1f;
            return Mathf.Lerp(Mathf.Lerp(At(x0, y0), At(x0 + 1, y0), tx),
                Mathf.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), tx), ty);
        }

        static Texture2D Texture(string name, int width, int height, Func<int, int, Color> colour)
        {
            string path = $"{TextureFolder}/{name}.png";
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = colour(x, y);
            texture.SetPixels(pixels);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 8;    // the road is always seen at a grazing angle
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------------------------------------------------------------- car

        static Material[] CarMaterials()
        {
            Material M(string name, Color colour, float metallic, float smoothness, Color? glow = null)
            {
                var material = Lit($"{CarMaterialFolder}/{name}.mat", colour, smoothness, null, metallic);
                material.name = name;
                if (glow.HasValue)
                {
                    material.EnableKeyword("_EMISSION");
                    material.SetColor("_EmissionColor", glow.Value);
                }
                return material;
            }

            var glass = Transparent(M("CarGlass", new Color(0.10f, 0.16f, 0.20f, 0.30f), 0.1f, 0.92f));

            return new[]
            {
                M("CarPaint", new Color(0.55f, 0.09f, 0.05f), 0.5f, 0.72f),
                glass,
                M("CarTire", new Color(0.045f, 0.045f, 0.05f), 0f, 0.15f),
                M("CarRim", new Color(0.78f, 0.80f, 0.84f), 0.9f, 0.7f),
                M("CarChrome", new Color(0.91f, 0.92f, 0.94f), 1f, 0.85f),
                M("CarTrim", new Color(0.07f, 0.075f, 0.08f), 0.1f, 0.4f),
                M("CarInterior", new Color(0.13f, 0.135f, 0.145f), 0f, 0.25f),
                M("CarLeather", new Color(0.18f, 0.14f, 0.12f), 0f, 0.4f),
                M("CarHeadlight", new Color(0.99f, 0.98f, 0.92f), 0f, 0.9f, new Color(0.5f, 0.48f, 0.42f)),
                M("CarTaillight", new Color(0.74f, 0.03f, 0.03f), 0f, 0.85f, new Color(0.5f, 0.02f, 0.01f)),
                M("CarBrakeDisc", new Color(0.46f, 0.47f, 0.49f), 0.8f, 0.55f),
            };
        }

        static void ImportCar(Material[] materials)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(CarModel);
            importer.bakeAxisConversion = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importBlendShapes = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var material in materials)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), material);
            importer.SaveAndReimport();
        }

        static CarController BuildCar()
        {
            var root = new GameObject("Car");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CarModel));
            model.transform.SetParent(root.transform, false);
            model.name = "Model";

            var body = root.AddComponent<Rigidbody>();
            body.mass = 1350f;
            body.linearDamping = 0.02f;
            body.angularDamping = 0.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;

            var chassis = root.AddComponent<BoxCollider>();
            chassis.center = new Vector3(0f, 0.57f, 0f);
            chassis.size = new Vector3(1.70f, 0.5f, 4.2f);
            var cabin = root.AddComponent<BoxCollider>();
            cabin.center = new Vector3(0f, 1.08f, -0.47f);
            cabin.size = new Vector3(1.30f, 0.52f, 1.80f);

            var car = root.AddComponent<CarController>();
            car.steeringWheel = Find(model.transform, "SteeringWheel");
            string[] names = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
            for (int i = 0; i < names.Length; i++)
            {
                var mesh = Find(model.transform, names[i]);
                car.wheelMeshes[i] = mesh;
                car.wheels[i] = Wheel(root.transform, "Collider " + names[i], mesh.position);
            }

            // What opens. Turning about up swings a left door's back edge out; about right, a negative angle lifts a
            // front edge and a positive one a back edge.
            CarPart Part(string name, CarPart.Kind kind, Vector3 axis, float angle)
            {
                var part = Find(model.transform, name).gameObject.AddComponent<CarPart>();
                part.kind = kind;
                part.axis = axis;
                part.openAngle = angle;
                return part;
            }

            var parts = root.AddComponent<CarParts>();
            parts.driverDoor = Part("Door_FL", CarPart.Kind.Door, Vector3.up, 62f);
            parts.passengerDoor = Part("Door_FR", CarPart.Kind.Door, Vector3.up, -62f);
            parts.rearLeftDoor = Part("Door_RL", CarPart.Kind.Door, Vector3.up, 62f);
            parts.rearRightDoor = Part("Door_RR", CarPart.Kind.Door, Vector3.up, -62f);
            parts.hood = Part("Hood", CarPart.Kind.Hood, Vector3.right, -48f);
            parts.trunk = Part("Trunk", CarPart.Kind.Trunk, Vector3.right, 65f);
            return car;
        }

        // Tuning carried over from the Real House car.
        static WheelCollider Wheel(Transform parent, string name, Vector3 axle)
        {
            const float radius = 0.33f, travel = 0.18f;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = axle + Vector3.up * travel * 0.5f;
            var wheel = go.AddComponent<WheelCollider>();
            wheel.mass = 20f;
            wheel.radius = radius;
            wheel.wheelDampingRate = 0.25f;
            wheel.suspensionDistance = travel;
            wheel.forceAppPointDistance = 0.1f;
            wheel.suspensionSpring = new JointSpring { spring = 34000f, damper = 4500f, targetPosition = 0.5f };

            var forward = wheel.forwardFriction;
            forward.extremumSlip = 0.4f;
            forward.extremumValue = 1.2f;
            forward.asymptoteSlip = 0.8f;
            forward.asymptoteValue = 0.7f;
            forward.stiffness = 1.35f;
            wheel.forwardFriction = forward;

            var side = wheel.sidewaysFriction;
            side.extremumSlip = 0.25f;
            side.extremumValue = 1.2f;
            side.asymptoteSlip = 0.5f;
            side.asymptoteValue = 0.75f;
            side.stiffness = 1.55f;
            wheel.sidewaysFriction = side;
            return wheel;
        }

        static Transform Find(Transform root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name)
            ?? throw new InvalidOperationException($"{CarModel} has no part called {name}.");

        // ---------------------------------------------------------------- player

        // No body to draw: the player is only ever seen from their own eyes.
        static Walker BuildPlayer(CarController car)
        {
            var player = new GameObject("Player");
            var body = player.AddComponent<CharacterController>();
            body.height = Walker.BodyHeight;
            body.radius = Walker.BodyRadius;
            body.center = new Vector3(0f, Walker.BodyHeight / 2f, 0f);
            body.skinWidth = 0.03f;
            body.stepOffset = 0.35f;
            body.slopeLimit = 50f;
            // At high frame rates each step is tiny, and the default would ignore it.
            body.minMoveDistance = 0f;
            var walker = player.AddComponent<Walker>();
            walker.car = car;
            walker.parts = car.GetComponent<CarParts>();
            walker.exitPoint = Find(car.transform, "ExitPoint");
            return walker;
        }

        // ---------------------------------------------------------------- scene

        static void BuildScene(UnityEngine.SceneManagement.Scene scene, WorldSettings settings,
            TileBuilder.Materials materials)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            var car = BuildCar();
            var world = new GameObject("World").AddComponent<WorldStreamer>();
            world.settings = settings;
            world.materials = materials;
            world.car = car;

            var walker = BuildPlayer(car);
            walker.world = world;
            world.walker = walker;

            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.nearClipPlane = 0.08f;
            camera.farClipPlane = 600f;
            camera.gameObject.AddComponent<AudioListener>();
            camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            camera.transform.SetPositionAndRotation(new Vector3(2f, 2.5f, -7f), Quaternion.Euler(10f, 0f, 0f));
            var view = camera.gameObject.AddComponent<DriveCamera>();
            view.car = car;
            view.world = world;
            view.driverEyes = Find(car.transform, "CameraInterior");
            view.walker = walker;

            var input = new GameObject("Controls").AddComponent<DriveInput>();
            input.car = car;
            input.world = world;
            input.view = view;
            car.input = input;
            input.walker = walker;
            input.parts = car.GetComponent<CarParts>();
            walker.input = input;
            input.together = new GameObject("Together Menu").AddComponent<TogetherMenu>();

            var companion = new GameObject("Companion").AddComponent<Companion>();
            companion.world = world;
            companion.walker = walker;
            companion.car = car;
            companion.view = view;

            var sky = AssetDatabase.LoadAssetAtPath<Material>($"{WorldMaterialFolder}/Sky.mat");
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(sky, $"{WorldMaterialFolder}/Sky.mat");
            }
            sky.SetColor("_SkyTint", new Color(0.52f, 0.55f, 0.60f));
            sky.SetColor("_GroundColor", Haze);
            sky.SetFloat("_AtmosphereThickness", 0.8f);
            sky.SetFloat("_Exposure", 1.15f);

            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.60f, 0.66f, 0.76f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.55f, 0.47f);
            RenderSettings.ambientGroundColor = new Color(0.38f, 0.29f, 0.21f);
            // The fog hides where the land ends, so it must close before the view distance runs out.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Haze;
            RenderSettings.fogStartDistance = 220f;
            RenderSettings.fogEndDistance = 375f;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
