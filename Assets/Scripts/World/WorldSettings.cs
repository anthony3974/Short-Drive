using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// Every number that shapes the world (Assets/World/WorldSettings.asset). Change one while the game is playing and
    /// the world is rebuilt around the car; the change is kept after you stop.
    /// </summary>
    [CreateAssetMenu(menuName = "Short Drive/World Settings")]
    public class WorldSettings : ScriptableObject
    {
        public int seed = 1;

        [Header("Road")]
        [Range(5f, 14f)] public float roadWidth = 8f;
        [Tooltip("How far the road swings left and right, in metres.")]
        [Range(0f, 200f)] public float curveAmount = 55f;
        [Tooltip("Metres from one bend to the next. Shorter is twistier.")]
        [Range(150f, 2000f)] public float curveLength = 500f;
        [Tooltip("How far the road rises and falls, in metres.")]
        [Range(0f, 40f)] public float roadRise = 7f;
        [Range(100f, 2000f)] public float riseLength = 380f;
        [Tooltip("Metres of straight, level road at the start.")]
        [Range(0f, 600f)] public float straightStart = 120f;

        [Header("Land")]
        [Tooltip("Height of the big hills, in metres.")]
        [Range(0f, 60f)] public float hillHeight = 14f;
        [Range(60f, 1000f)] public float hillSize = 240f;
        [Tooltip("Height of the small bumps, in metres.")]
        [Range(0f, 5f)] public float bumpHeight = 0.9f;
        [Range(10f, 100f)] public float bumpSize = 28f;
        [Tooltip("Level ground beside the road, in metres.")]
        [Range(4f, 30f)] public float verge = 5f;
        [Tooltip("Metres over which the land rises from the verge to full hills.")]
        [Range(5f, 150f)] public float blend = 55f;

        [Header("Scenery (per 96 m square)")]
        [Range(0, 60)] public int rocks = 9;
        [Range(0, 60)] public int cacti = 7;
        [Range(0, 200)] public int scrub = 45;
        [Tooltip("Metres of road between buildings.")]
        [Range(150f, 3000f)] public float buildingSpacing = 600f;

        [Header("View")]
        [Tooltip("How many 96 m squares are loaded in each direction. The biggest cost on a phone.")]
        [Range(2, 7)] public int viewDistance = 4;

        /// <summary>Goes up on every change in the Inspector; the world streamer rebuilds when it does.</summary>
        public int Version { get; private set; }

        void OnValidate() => Version++;
    }
}
