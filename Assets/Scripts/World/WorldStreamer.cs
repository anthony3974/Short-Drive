using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// Keeps land and road built round the player (in the car or on foot) and drops what's left behind, so the drive
    /// never ends. Far from the middle of the scene, floats lose precision and things start to shake, so now and then
    /// everything is moved
    /// back: <see cref="OriginX"/>/<see cref="OriginZ"/> say where the scene's middle now is in the world.
    /// </summary>
    public class WorldStreamer : MonoBehaviour
    {
        public WorldSettings settings;
        public TileBuilder.Materials materials;
        public CarController car;
        public Walker walker;

        [Tooltip("The world moves back when the player gets this far from the middle of the scene.")]
        public float originShiftDistance = 1000f;
        [Tooltip("Most squares of land built in one frame while driving.")]
        public int tilesPerFrame = 2;

        public WorldShape Shape { get; private set; }
        public double OriginX { get; private set; }
        public double OriginZ { get; private set; }
        public int LandCount => land.Count;
        public Home Home { get; private set; }

        class Piece
        {
            public GameObject Object;
            public double X, Z;
        }

        readonly Dictionary<Vector2Int, Piece> land = new();
        readonly Dictionary<int, Piece> roads = new();
        readonly List<Vector2Int> wanted = new();
        TileBuilder builder;
        int version;

        public double CarWorldX => OriginX + car.transform.position.x;
        public double CarWorldZ => OriginZ + car.transform.position.z;

        /// <summary>What the world is built around.</summary>
        Transform Focus => walker != null && walker.OnFoot ? walker.transform : car.transform;

        public bool HasLand(double x, double z) => land.ContainsKey(new Vector2Int(
            (int)Math.Floor(x / TileBuilder.Size), (int)Math.Floor(z / TileBuilder.Size)));

        void Awake()
        {
            // In someone else's game the world comes from their seed. This works on a copy, so the asset keeps its own seed.
            if (Together.PendingSeed is int seed && seed != settings.seed)
            {
                settings = Instantiate(settings);
                settings.seed = seed;
            }
        }

        void Start()
        {
            Generate();
            PutCarInGarage();
            if (walker != null) walker.StartAtHome();
        }

        void Generate()
        {
            version = settings.Version;
            Shape = new WorldShape(settings);
            builder = new TileBuilder(Shape, settings, materials);
            BuildHome();
            Stream(int.MaxValue);
            Physics.SyncTransforms();
        }

        // Kept for the whole drive, so its doors stay as they were left; hidden while the land under it is unloaded.
        void BuildHome()
        {
            Home = HomeBuilder.Build(Shape, materials, transform);
            if (walker != null)
                foreach (var door in Home.Doors)
                    door.player = walker.GetComponent<CharacterController>();
            PositionHome();
        }

        void PositionHome()
        {
            var at = Shape.BuildingAt(0);
            Home.transform.position = new Vector3((float)(at.X - OriginX), Shape.RoadHeight(at.Z),
                (float)(at.Z - OriginZ));
        }

        void PutCarInGarage()
        {
            car.Place(Home.CarPosition, Home.CarRotation);
        }

        void Update()
        {
            if (settings.Version != version)
            {
                bool atHome = Home.Contains(car.transform.position);
                Clear();
                Generate();
                if (atHome) PutCarInGarage();
                else car.PlaceOnRoad(this, CarWorldZ);
                // A car left far behind has no land to settle on.
                if (car.Parked && !HasLand(CarWorldX, CarWorldZ)) car.Freeze();
                if (walker != null && walker.OnFoot) walker.StandOnGround();
                return;
            }
            ShiftOrigin();
            Stream(tilesPerFrame);
        }

        void ShiftOrigin()
        {
            var at = Focus.position;
            if (Mathf.Abs(at.x) < originShiftDistance && Mathf.Abs(at.z) < originShiftDistance) return;

            ShiftBy(WholeTiles(at));
        }

        // Whole tiles, so tile corners stay on round numbers.
        static Vector3 WholeTiles(Vector3 at) => new(Mathf.Round(at.x / TileBuilder.Size) * TileBuilder.Size, 0f,
            Mathf.Round(at.z / TileBuilder.Size) * TileBuilder.Size);

        void ShiftBy(Vector3 shift)
        {
            OriginX += shift.x;
            OriginZ += shift.z;
            foreach (var piece in land.Values) Position(piece);
            foreach (var piece in roads.Values) Position(piece);
            PositionHome();
            car.Shift(-shift);
            if (walker != null) walker.Shift(-shift);
            Physics.SyncTransforms();
        }

        /// <summary>
        /// Puts the player on foot at a place in the world, however far from here, with the land round it built at once.
        /// This is how a phone that joins arrives where the other player is.
        /// </summary>
        public void Arrive(double x, double z, float y, float heading)
        {
            var at = new Vector3((float)(x - OriginX), y, (float)(z - OriginZ));
            if (Mathf.Abs(at.x) >= originShiftDistance || Mathf.Abs(at.z) >= originShiftDistance) ShiftBy(WholeTiles(at));
            walker.Stand(new Vector3((float)(x - OriginX), y, (float)(z - OriginZ)), heading);
            Stream(int.MaxValue);
            Physics.SyncTransforms();
        }

        void Position(Piece piece) => piece.Object.transform.position =
            new Vector3((float)(piece.X - OriginX), 0f, (float)(piece.Z - OriginZ));

        void Stream(int budget)
        {
            var focus = Focus.position;
            int cx = (int)Math.Floor((OriginX + focus.x) / TileBuilder.Size);
            int cz = (int)Math.Floor((OriginZ + focus.z) / TileBuilder.Size);
            int r = settings.viewDistance;

            // Drop land a tile further out than it's built, so driving along an edge doesn't rebuild it endlessly.
            Remove(land, key => Mathf.Abs(key.x - cx) > r + 1 || Mathf.Abs(key.y - cz) > r + 1);
            Remove(roads, iz => Mathf.Abs(iz - cz) > r + 1);

            for (int iz = cz - r; iz <= cz + r; iz++)
            {
                if (roads.ContainsKey(iz)) continue;
                var road = builder.BuildRoad(iz, transform, out double x);
                var piece = new Piece { Object = road, X = x, Z = iz * (double)TileBuilder.Size };
                Position(piece);
                roads.Add(iz, piece);
            }

            wanted.Clear();
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                var key = new Vector2Int(cx + dx, cz + dz);
                if (dx * dx + dz * dz <= r * r + r && !land.ContainsKey(key)) wanted.Add(key);
            }
            var middle = new Vector2Int(cx, cz);
            wanted.Sort((a, b) => (a - middle).sqrMagnitude.CompareTo((b - middle).sqrMagnitude));

            for (int i = 0; i < wanted.Count && i < budget; i++)
            {
                var key = wanted[i];
                var piece = new Piece
                {
                    Object = builder.BuildLand(key.x, key.y, transform),
                    X = key.x * (double)TileBuilder.Size,
                    Z = key.y * (double)TileBuilder.Size,
                };
                Position(piece);
                land.Add(key, piece);
            }

            var home = Shape.BuildingAt(0);
            Home.gameObject.SetActive(HasLand(home.X, home.Z));
        }

        static void Remove<T>(Dictionary<T, Piece> pieces, Func<T, bool> gone)
        {
            List<T> old = null;
            foreach (var key in pieces.Keys)
                if (gone(key)) (old ??= new List<T>()).Add(key);
            if (old == null) return;
            foreach (var key in old)
            {
                Dispose(pieces[key].Object);
                pieces.Remove(key);
            }
        }

        // Generated meshes aren't freed with their objects. Buildings and items use Unity's shared cube and cylinder, which must stay.
        static void Dispose(GameObject piece)
        {
            foreach (var filter in piece.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh != null && filter.sharedMesh.name != "Cube" &&
                    filter.sharedMesh.name != "Cylinder") Destroy(filter.sharedMesh);
            piece.SetActive(false);
            Destroy(piece);
        }

        void Clear()
        {
            Remove(land, _ => true);
            Remove(roads, _ => true);
            if (Home == null) return;
            Dispose(Home.gameObject);
            Home = null;
        }
    }
}
