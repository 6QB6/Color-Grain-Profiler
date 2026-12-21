// Bridges the Neon XR Core package to GazeSource. The package is optional: install
// com.pupil-labs.neon-xr.core, add its NeonXR prefab to the scene, and add the scripting
// define symbol COLOR_GRAIN_NEON_XR. See README.
#if COLOR_GRAIN_NEON_XR
using PupilLabs;
using UnityEngine;

namespace ColorGrain.Search
{
    public sealed class NeonGazeSource : GazeSource
    {
        [SerializeField] private NeonGazeDataProvider provider = null;
        [SerializeField] private DeviceManager deviceManager = null;

        public override string CompanionHost => deviceManager != null ? deviceManager.SelectedDeviceIp : null;
        public override string Description => "Neon XR Core (gazeDataReady, bound to the Unity frame rate)";

        private void OnEnable()
        {
            if (provider == null)
                provider = FindObjectOfType<NeonGazeDataProvider>();
            if (deviceManager == null)
                deviceManager = FindObjectOfType<DeviceManager>();
            if (provider != null)
                provider.gazeDataReady.AddListener(OnGazeDataReady);
            else
                Debug.LogWarning("NeonGazeSource: no NeonGazeDataProvider in the scene.");
        }

        private void OnDisable()
        {
            if (provider != null)
                provider.gazeDataReady.RemoveListener(OnGazeDataReady);
        }

        private void OnGazeDataReady(GazeDataProvider source)
        {
            // The package reports the ray relative to the XR camera after the mount calibration.
            Ray ray = source.GazeRay;
            RTSPClient client = provider.RTSPClient;
            Emit(new Sample
            {
                deviceTimestampMs = client != null ? client.GazeData.timestampMs : 0,
                originHead = ray.origin, directionHead = ray.direction,
                worn = client == null || client.GazeData.worn
            });
        }
    }
}
#endif
