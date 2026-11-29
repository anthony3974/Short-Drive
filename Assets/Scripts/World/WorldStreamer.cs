using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// Keeps land and road built round the car and drops what's left behind, so the drive never ends. Far from the
    /// middle of the scene, floats lose precision and the car starts to shake, so now and then everything is moved
    /// back: <see cref="OriginX"/>/<see cref="OriginZ"/> say where the scene's middle now is in the world.
    /// </summary>
    public class WorldStreamer : MonoBehaviour
    {
        public WorldSettings settings;
        public TileBuilder.Materials materials;
        public CarController car;

        [Tooltip("The world moves back when the car gets this far from the middle of the scene.")]
        public float originShiftDistance = 1000f;
        [Tooltip("Most squares of land built in one frame while driving.")]
        public int tilesPerFrame = 2;

        public WorldShape Shape { get; private set; }
        public double OriginX { get; private set; }
        public double OriginZ { get; private set; }
        public int LandCount => land.Count;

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

        void Start()
        {
            Generate();
            car.PlaceOnRoad(this, 0.0);
        }

        void Generate()
        {
            version = settings.Version;
            Shape = new WorldShape(settings);
            builder = new TileBuilder(Shape, settings, materials);
            Stream(int.MaxValue);
            Physics.SyncTransforms();
        }

        void Update()
        {
            if (settings.Version != version)
            {
                Clear();
                Generate();
                car.PlaceOnRoad(this, CarWorldZ);
                return;
            }
            ShiftOrigin();
            Stream(tilesPerFrame);
        }

        void ShiftOrigin()
        {
            var at = car.transform.position;
            if (Mathf.Abs(at.x) < originShiftDistance && Mathf.Abs(at.z) < originShiftDistance) return;

            // Whole tiles, so tile corners stay on round numbers.
            var shift = new Vector3(Mathf.Round(at.x / TileBuilder.Size) * TileBuilder.Size, 0f,
                Mathf.Round(at.z / TileBuilder.Size) * TileBuilder.Size);
            OriginX += shift.x;
            OriginZ += shift.z;
            foreach (var piece in land.Values) Position(piece);
            foreach (var piece in roads.Values) Position(piece);
            car.Shift(-shift);
            Physics.SyncTransforms();
        }

        void Position(Piece piece) => piece.Object.transform.position =
            new Vector3((float)(piece.X - OriginX), 0f, (float)(piece.Z - OriginZ));

        void Stream(int budget)
        {
            int cx = (int)Math.Floor(CarWorldX / TileBuilder.Size);
            int cz = (int)Math.Floor(CarWorldZ / TileBuilder.Size);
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

        // Generated meshes aren't freed with their objects. Buildings use Unity's shared cube, which must stay.
        static void Dispose(GameObject piece)
        {
            foreach (var filter in piece.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh != null && filter.sharedMesh.name != "Cube") Destroy(filter.sharedMesh);
            piece.SetActive(false);
            Destroy(piece);
        }

        void Clear()
        {
            Remove(land, _ => true);
            Remove(roads, _ => true);
        }
    }
}
