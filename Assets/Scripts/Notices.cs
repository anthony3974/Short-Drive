using System;

namespace ShortDrive
{
    /// <summary>Short messages for the player ("Took the water"), shown on screen by <see cref="DriveInput"/>.</summary>
    public static class Notices
    {
        public static event Action<string> Said;

        public static void Say(string text) => Said?.Invoke(text);
    }
}
