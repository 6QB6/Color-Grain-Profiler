using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace ColorGrain
{
    internal sealed class ExperimentPanel : IDisposable
    {
        internal enum DisplayMode { Instructions, OutlineCheck, Trial }

        private readonly Material material;
        private readonly Texture2D paletteTexture;
        private readonly Mesh mesh;
        private readonly Transform panel;
        private readonly Text body;
        private readonly Text cue;
        private readonly Text progress;
        private readonly Text footer;

        public Transform Transform => panel;

        public ExperimentPanel(Transform root, StudySettings settings, Shader shader, Font font)
        {
            panel = new GameObject("Planar Stimulus Panel").transform;
            panel.SetParent(root, false);
            float distance = settings.viewingDistanceMetres;
            float width = StudyProtocol.AngularDiameter(distance, settings.panelWidthDegrees);
            float height = StudyProtocol.AngularDiameter(distance, settings.panelHeightDegrees);

            mesh = new Mesh { name = "Metric stimulus plane" };
            mesh.vertices = new[]
            {
                new Vector3(-width / 2, -height / 2), new Vector3(width / 2, -height / 2),
                new Vector3(-width / 2, height / 2), new Vector3(width / 2, height / 2)
            };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            panel.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = panel.gameObject.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            material = new Material(shader) { name = "Color Grain Unlit (runtime)" };
            renderer.sharedMaterial = material;
            material.SetVector("_PanelMetres", new Vector4(width, height, 0, 0));
            material.SetVector("_StimulusMetres", new Vector4(
                StudyProtocol.AngularDiameter(distance, StudyProtocol.InnerDiameterDegrees) * .5f,
                StudyProtocol.AngularDiameter(distance, StudyProtocol.OuterDiameterDegrees) * .5f,
                StudyProtocol.OutlineWidth(distance), 0));
            material.SetVector("_Grid", new Vector4(settings.mosaicGrid.x, settings.mosaicGrid.y, 0, 0));
            material.SetFloat("_MosaicRate", settings.mosaicCyclesPerSecond);
            material.SetFloat("_PaletteCount", settings.paletteSrgb.Length);
            paletteTexture = new Texture2D(settings.paletteSrgb.Length, 1, TextureFormat.RGBAHalf,
                mipChain: false, linear: true)
            {
                name = "Voronoi palette (runtime)",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            // Upload the decoded palette directly so the texture does not apply another sRGB conversion.
            var palette = new ushort[4 * settings.paletteSrgb.Length];
            for (int i = 0; i < settings.paletteSrgb.Length; i++)
            {
                Vector4 rgb = RenderRgb(settings.paletteSrgb[i]);
                int offset = 4 * i;
                palette[offset] = Mathf.FloatToHalf(rgb.x);
                palette[offset + 1] = Mathf.FloatToHalf(rgb.y);
                palette[offset + 2] = Mathf.FloatToHalf(rgb.z);
                palette[offset + 3] = Mathf.FloatToHalf(1f);
            }
            paletteTexture.SetPixelData(palette, 0);
            paletteTexture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            material.SetTexture("_PaletteTexture", paletteTexture);

            Canvas canvas = new GameObject("Experiment Text", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 1;
            canvas.transform.SetParent(panel, false);
            // The HUD is slightly nearer than the stimulus so its depth test is unambiguous.
            canvas.transform.localPosition = new Vector3(0, 0, -.0015f);
            const int LayoutWidth = 1600;
            var rect = (RectTransform)canvas.transform;
            rect.sizeDelta = new Vector2(LayoutWidth, LayoutWidth * height / width);
            rect.localScale = Vector3.one * (width / LayoutWidth);

            body = CreateLabel(canvas.transform, font, "Instructions", new Vector2(.05f, .19f),
                new Vector2(.95f, .81f), 40, TextAnchor.MiddleCenter, false);
            cue = CreateLabel(canvas.transform, font, "Direction Cue", new Vector2(.31f, .865f),
                new Vector2(.69f, .98f), 36, TextAnchor.MiddleCenter, true);
            progress = CreateLabel(canvas.transform, font, "Trial Progress", new Vector2(.72f, .865f),
                new Vector2(.99f, .98f), 28, TextAnchor.MiddleCenter, true);
            footer = CreateLabel(canvas.transform, font, "Status", new Vector2(.06f, .015f),
                new Vector2(.94f, .13f), 32, TextAnchor.MiddleCenter, true);
        }

        public void Recenter(Transform eye, float distance)
        {
            Quaternion rotation = Quaternion.LookRotation(eye.forward, eye.up);
            panel.SetPositionAndRotation(eye.position + eye.forward * distance, rotation);
        }

        public void SetSeed(int seed) => material.SetFloat("_Seed", seed);

        public void SetMosaicColorRate(float rate) => material.SetFloat("_MosaicColorRate", rate);

        public void Present(DisplayMode mode, string center, string direction, string counter, string status)
        {
            material.SetFloat("_Mode", (float)mode);
            SetText(body, center);
            SetText(cue, direction);
            SetText(progress, counter);
            SetText(footer, status);
        }

        public void SetTrialColors(TrialCheckpoint trial)
        {
            material.SetVector("_ReferenceRgb", RenderRgb(trial.trial.referenceSrgb));
            material.SetVector("_ComparisonRgb", RenderRgb(trial.Comparison));
            material.SetFloat("_MosaicSeconds", trial.mosaicSeconds);
        }

        public AlignmentRecord Measure(Camera camera, bool stereo, float distance)
        {
            Transform eye = camera.transform;
            Vector3 toPanel = panel.position - eye.position;
            return new AlignmentRecord
            {
                timestampUtc = StudyProtocol.UtcNow(), nominalDistanceMetres = distance,
                actualEyeToPanelMetres = toPanel.magnitude,
                angleFromPanelNormalDegrees = Vector3.Angle(panel.forward, toPanel),
                gazeOffsetDegrees = Vector3.Angle(eye.forward, toPanel),
                estimatedMinimumOutlinePixels = EstimateOutlinePixels(camera, stereo, toPanel.magnitude, distance),
                panelPosition = panel.position, panelRotation = panel.rotation, eyePosition = eye.position
            };
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(material);
            UnityEngine.Object.Destroy(paletteTexture);
            UnityEngine.Object.Destroy(panel.gameObject);
        }

        private static float EstimateOutlinePixels(Camera camera, bool stereo, float distance, float nominal)
        {
            if (distance <= 0f)
                return 0f;
            float width = stereo ? XRSettings.eyeTextureWidth : camera.pixelWidth;
            float height = stereo ? XRSettings.eyeTextureHeight : camera.pixelHeight;
            float density = ProjectionDensity(camera.projectionMatrix, width, height);
            if (stereo)
                density = Mathf.Min(
                    ProjectionDensity(camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left), width, height),
                    ProjectionDensity(camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right), width, height));
            return .5f * density * StudyProtocol.OutlineWidth(nominal) / distance;
        }

        private static float ProjectionDensity(Matrix4x4 projection, float width, float height) =>
            Mathf.Min(Mathf.Abs(projection.m00) * width, Mathf.Abs(projection.m11) * height);

        private static void SetText(Text text, string value)
        {
            bool visible = !string.IsNullOrEmpty(value);
            text.transform.parent.gameObject.SetActive(visible);
            if (visible && text.text != value)
                text.text = value;
        }

        private static Text CreateLabel(Transform parent, Font font, string name, Vector2 min, Vector2 max,
            int fontSize, TextAnchor alignment, bool backdrop)
        {
            var group = new GameObject(name, typeof(RectTransform));
            var groupRect = group.GetComponent<RectTransform>();
            groupRect.SetParent(parent, false);
            groupRect.anchorMin = min;
            groupRect.anchorMax = max;
            groupRect.offsetMin = groupRect.offsetMax = Vector2.zero;
            if (backdrop)
            {
                Image image = group.AddComponent<Image>();
                image.color = new Color(0f, 0f, 0f, .88f);
                image.raycastTarget = false;
            }

            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.rectTransform.SetParent(groupRect, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(12, 4);
            label.rectTransform.offsetMax = new Vector2(-12, -4);
            label.font = font;
            label.fontSize = fontSize;
            label.alignment = alignment;
            label.lineSpacing = 1.12f;
            label.color = Color.white;
            label.raycastTarget = false;
            return label;
        }

        private static Vector4 RenderRgb(Vector3 srgb)
        {
            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                return new Vector4(Decode(srgb.x), Decode(srgb.y), Decode(srgb.z), 1f);
            return new Vector4(srgb.x, srgb.y, srgb.z, 1f);
        }

        private static float Decode(float channel) => channel <= .04045f
            ? channel / 12.92f : Mathf.Pow((channel + .055f) / 1.055f, 2.4f);
    }
}
