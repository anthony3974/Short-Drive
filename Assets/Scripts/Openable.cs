using UnityEngine;

namespace ShortDrive
{
    /// <summary>Something that opens and shuts, on the car or on the house, worked by looking at it.</summary>
    public abstract class Openable : MonoBehaviour
    {
        public bool IsOpen { get; private set; }
        /// <summary>Not open, and done moving.</summary>
        public abstract bool IsShut { get; }
        /// <summary>What it's called in a prompt.</summary>
        public abstract string Label { get; }
        /// <summary>False while something is in the way of shutting it.</summary>
        public virtual bool CanClose => true;

        public void Open() => IsOpen = true;

        public void Close()
        {
            if (CanClose) IsOpen = false;
        }

        /// <summary>False if it should have shut and couldn't.</summary>
        public bool Toggle()
        {
            if (IsOpen && !CanClose) return false;
            IsOpen = !IsOpen;
            return true;
        }

        /// <summary>Whether a ray meets this, wherever it has swung to, and how far along.</summary>
        public abstract bool Hit(Ray ray, out float distance);
    }
}
