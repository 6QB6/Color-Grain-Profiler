using System;
using UnityEngine;

namespace ColorGrain.Search
{
    // Real-time gaze is recorded as it arrives and never changes the stimulus.
    // Derive from this class to feed samples from an eye tracker.
    public abstract class GazeSource : MonoBehaviour
    {
        public struct Sample
        {
            // Timestamp reported by the eye tracker, in milliseconds. Zero when unknown.
            public double deviceTimestampMs;
            // Ray in the coordinate frame of the head (the XR camera).
            public Vector3 originHead;
            public Vector3 directionHead;
            public bool worn;
        }

        public event Action<Sample> SampleReady;

        // Address of the Neon Companion phone, when the source knows it.
        public virtual string CompanionHost => null;
        public virtual string Description => GetType().Name;

        protected void Emit(Sample sample) => SampleReady?.Invoke(sample);
    }
}
