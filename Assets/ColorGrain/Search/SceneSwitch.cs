using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace ColorGrain.Search
{
    // Lets the researcher move between the Profiler and the gaze task from the ID screen.
    public static class SceneSwitch
    {
        public const string ProfilerScene = "ColorGrainExperiment";
        public const string SearchScene = "ColorGrainSearch";
        public const string Hint = "F2 또는 왼손 X";
        private static bool wasHeld = true;

        public static bool Available(string scene) => Application.CanStreamedLevelBeLoaded(scene);

        // True on the frame F2 or the left controller's primary button goes down.
        public static bool Requested(Keyboard keyboard)
        {
            bool held = false;
            UnityEngine.XR.InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (left.isValid)
                left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out held);
            bool pressed = held && !wasHeld;
            wasHeld = held;
            return pressed || (keyboard != null && keyboard.f2Key.wasPressedThisFrame);
        }

        public static void Load(string scene)
        {
            // A button still held from the previous scene must not switch straight back.
            wasHeld = true;
            SceneManager.LoadScene(scene);
        }
    }
}
