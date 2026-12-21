using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.XR.Management;

namespace ColorGrain.Editor
{
    // Linux and Windows share Standalone settings. Give Linux an empty manager
    // before OpenXR validates the build and XR Management selects preloaded assets.
    internal sealed class LinuxKeyboardBuild : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder => -1000;
        private static XRGeneralSettings settings;
        private static XRManagerSettings original;
        private static XRManagerSettings empty;

        public void OnPreprocessBuild(BuildReport report)
        {
            Restore();
            if (report.summary.platform != BuildTarget.StandaloneLinux64)
                return;

            settings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (settings == null)
                return;

            original = settings.Manager;
            empty = ScriptableObject.CreateInstance<XRManagerSettings>();
            empty.hideFlags = HideFlags.HideAndDontSave;
            settings.Manager = empty;
            // Failed builds can skip postprocessing.
            EditorApplication.delayCall += Restore;
        }

        public void OnPostprocessBuild(BuildReport report) => Restore();

        private static void Restore()
        {
            EditorApplication.delayCall -= Restore;
            if (settings != null && settings.Manager == empty)
                settings.Manager = original;
            if (empty != null)
                Object.DestroyImmediate(empty);
            settings = null;
            original = empty = null;
        }
    }
}
