using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace ColorGrain.Search
{
    // World-fixed planar panel with a uniform or mosaic background and one quad per disc.
    // Disc geometry is defined in visual angle from the aligned eye position.
    internal sealed class SearchPanel : IDisposable
    {
        private const float QuadMarginDegrees = .15f;
        private const float DepthTestLessEqual = 4f;
        private const float DepthTestAlways = 8f;

        private readonly Material backgroundMaterial;
        private readonly Material discMaterial;
        private readonly Mesh backgroundMesh;
        private readonly Mesh discMesh;
        private readonly Transform panel;
        private readonly Text body;
        private readonly Text footer;
        private readonly float distance;
        private readonly float outlineDegrees;
        private readonly List<Vector4> colorData = new List<Vector4>();
        private readonly List<Vector4> shapeData = new List<Vector4>();
        private readonly List<Vector2> panelUv = new List<Vector2>();
        private readonly Vector2 panelMetres;
        private Texture2D mosaicTexture;
        private int itemCount;
        private int markerCount;
        private float markerRadiusDegrees;
        private bool dirty;

        public Transform Transform => panel;

        public SearchPanel(Transform root, float viewingDistanceMetres, SearchSettings settings, Shader shader, Font font)
        {
            distance = viewingDistanceMetres;
            outlineDegrees = settings.outlineArcminutes / 60f;
            panel = new GameObject("Planar Search Panel").transform;
            panel.SetParent(root, false);
            float width = StudyProtocol.AngularDiameter(distance, settings.panelWidthDegrees);
            float height = StudyProtocol.AngularDiameter(distance, settings.panelHeightDegrees);
            panelMetres = new Vector2(width, height);

            backgroundMesh = new Mesh { name = "Search background plane" };
            backgroundMesh.vertices = new[]
            {
                new Vector3(-width / 2, -height / 2), new Vector3(width / 2, -height / 2),
                new Vector3(-width / 2, height / 2), new Vector3(width / 2, height / 2)
            };
            backgroundMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            var backgroundShape = new List<Vector4>();
            var backgroundColor = new List<Vector4>();
            for (int i = 0; i < 4; i++)
            {
                // zw carries the position on the panel for the mosaic, as in the disc layer.
                backgroundShape.Add(new Vector4(-1f, 0f, i % 2, i / 2));
                backgroundColor.Add(Vector4.zero);
            }
            backgroundMesh.SetUVs(1, backgroundColor);
            backgroundMesh.SetUVs(2, backgroundShape);
            backgroundMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            backgroundMesh.RecalculateBounds();

            backgroundMaterial = new Material(shader) { name = "Search background (runtime)" };
            backgroundMaterial.SetFloat("_ZTest", DepthTestLessEqual);
            backgroundMaterial.SetFloat("_ZWrite", 1f);
            AddRenderer(panel.gameObject, backgroundMesh, backgroundMaterial);

            discMesh = new Mesh { name = "Search discs" };
            discMesh.MarkDynamic();
            discMaterial = new Material(shader) { name = "Search discs (runtime)" };
            discMaterial.SetFloat("_ZTest", DepthTestAlways);
            discMaterial.SetFloat("_ZWrite", 0f);
            discMaterial.renderQueue = backgroundMaterial.renderQueue + 1;
            var discs = new GameObject("Discs");
            discs.transform.SetParent(panel, false);
            AddRenderer(discs, discMesh, discMaterial);

            Canvas canvas = new GameObject("Search Text", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 1;
            canvas.transform.SetParent(panel, false);
            // The HUD is slightly nearer than the stimulus so its depth test is unambiguous.
            canvas.transform.localPosition = new Vector3(0, 0, -.0015f);
            const int LayoutWidth = 1600;
            var rect = (RectTransform)canvas.transform;
            rect.sizeDelta = new Vector2(LayoutWidth, LayoutWidth * height / width);
            rect.localScale = Vector3.one * (width / LayoutWidth);
            body = CreateLabel(canvas.transform, font, "Instructions", new Vector2(.12f, .22f),
                new Vector2(.88f, .78f), 26, TextAnchor.MiddleCenter, false);
            footer = CreateLabel(canvas.transform, font, "Status", new Vector2(.2f, .03f),
                new Vector2(.8f, .13f), 21, TextAnchor.MiddleCenter, true);
            ShowText("", "");
        }

        private static void AddRenderer(GameObject target, Mesh mesh, Material material)
        {
            target.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = target.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            renderer.sharedMaterial = material;
        }

        // Builds one quad per search disc and per validation marker.
        public void SetLayout(SearchItem[] items, Vector2[] markersDegrees, float largestItemDiameterDegrees,
            float markerDiameterDegrees)
        {
            itemCount = items.Length;
            markerCount = markersDegrees.Length;
            markerRadiusDegrees = .5f * markerDiameterDegrees;
            int total = itemCount + markerCount;
            var vertices = new List<Vector3>(4 * total);
            var offsets = new List<Vector2>(4 * total);
            var triangles = new int[6 * total];
            colorData.Clear();
            shapeData.Clear();
            panelUv.Clear();

            for (int index = 0; index < total; index++)
            {
                bool marker = index >= itemCount;
                Vector2 degrees = marker ? markersDegrees[index - itemCount]
                    : new Vector2(items[index].xDegrees, items[index].yDegrees);
                float extent = (marker ? markerRadiusDegrees : .5f * largestItemDiameterDegrees)
                    + outlineDegrees + QuadMarginDegrees;

                // A small patch at eccentricity e is seen obliquely. Along the radial direction a
                // metre on the panel subtends cos^2(e) / d radians, and cos(e) / d tangentially.
                Vector2 centre = PanelMetres(degrees);
                float eccentricity = Mathf.Atan(centre.magnitude / distance);
                float cosine = Mathf.Cos(eccentricity);
                Vector2 radial = centre.magnitude > 1e-6f ? centre.normalized : Vector2.right;
                var tangential = new Vector2(-radial.y, radial.x);
                float radialMetres = extent * Mathf.Deg2Rad * distance / (cosine * cosine);
                float tangentialMetres = extent * Mathf.Deg2Rad * distance / cosine;

                for (int corner = 0; corner < 4; corner++)
                {
                    float a = corner % 2 == 0 ? -1f : 1f;
                    float b = corner < 2 ? -1f : 1f;
                    Vector2 position = centre + a * radialMetres * radial + b * tangentialMetres * tangential;
                    var uv = new Vector2(position.x / panelMetres.x + .5f, position.y / panelMetres.y + .5f);
                    vertices.Add(new Vector3(position.x, position.y, 0f));
                    offsets.Add(new Vector2(a * extent, b * extent));
                    colorData.Add(Vector4.zero);
                    panelUv.Add(uv);
                    shapeData.Add(new Vector4(0f, outlineDegrees, uv.x, uv.y));
                }
                int v = 4 * index;
                int t = 6 * index;
                triangles[t] = v;
                triangles[t + 1] = v + 2;
                triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 2;
                triangles[t + 4] = v + 3;
                triangles[t + 5] = v + 1;
            }

            discMesh.Clear();
            discMesh.SetVertices(vertices);
            discMesh.SetUVs(0, offsets);
            discMesh.SetUVs(1, colorData);
            discMesh.SetUVs(2, shapeData);
            discMesh.SetTriangles(triangles, 0);
            discMesh.RecalculateBounds();
            dirty = false;
        }

        // Uploads the static mosaic once. ShowStimulus decides how much of it is visible.
        public void SetMosaic(SearchMosaic.Image image)
        {
            if (mosaicTexture != null)
                UnityEngine.Object.Destroy(mosaicTexture);
            // An sRGB texture, so samples arrive in the same space as the decoded disc colors.
            mosaicTexture = new Texture2D(image.width, image.height, TextureFormat.RGBA32, true, false)
            {
                name = "Search mosaic (runtime)", filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp, anisoLevel = 4
            };
            mosaicTexture.SetPixels32(image.pixels);
            mosaicTexture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            backgroundMaterial.SetTexture("_MosaicTexture", mosaicTexture);
            discMaterial.SetTexture("_MosaicTexture", mosaicTexture);
        }

        public void Recenter(Transform eye)
        {
            Quaternion rotation = Quaternion.LookRotation(eye.forward, eye.up);
            panel.SetPositionAndRotation(eye.position + eye.forward * distance, rotation);
        }

        // Dark panel with text, as on the Profiler's instruction screens.
        public void ShowText(string center, string status)
        {
            backgroundMaterial.SetFloat("_Mode", 0f);
            discMaterial.SetFloat("_Mode", 0f);
            SetText(body, center);
            SetText(footer, status);
        }

        // mosaicWeight blends the uniform color toward the mosaic. It has no effect without SetMosaic.
        public void ShowStimulus(Vector3 backgroundSrgb, string status, float mosaicWeight = 0f)
        {
            Vector4 background = RenderRgb(backgroundSrgb, 1f);
            float weight = mosaicTexture != null ? Mathf.Clamp01(mosaicWeight) : 0f;
            backgroundMaterial.SetFloat("_Mode", 1f);
            discMaterial.SetFloat("_Mode", 1f);
            backgroundMaterial.SetFloat("_MosaicWeight", weight);
            discMaterial.SetFloat("_MosaicWeight", weight);
            backgroundMaterial.SetVector("_BackgroundRgb", background);
            discMaterial.SetVector("_BackgroundRgb", background);
            SetText(body, "");
            SetText(footer, status);
        }

        public void SetItems(Vector3[] srgb, float[] diameterDegrees, float visibility)
        {
            for (int i = 0; i < itemCount; i++)
                SetDisc(i, srgb[i], .5f * diameterDegrees[i], visibility);
        }

        public void SetItems(Vector3 srgb, float diameterDegrees, float visibility)
        {
            for (int i = 0; i < itemCount; i++)
                SetDisc(i, srgb, .5f * diameterDegrees, visibility);
        }

        // Shows at most one validation marker. Pass a negative index to hide them all.
        public void SetMarker(int index, float visibility)
        {
            for (int i = 0; i < markerCount; i++)
                SetDisc(itemCount + i, new Vector3(.92f, .92f, .92f), markerRadiusDegrees,
                    i == index ? visibility : 0f);
        }

        private void SetDisc(int index, Vector3 srgb, float radiusDegrees, float visibility)
        {
            Vector4 color = RenderRgb(srgb, Mathf.Clamp01(visibility));
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 uv = panelUv[4 * index + corner];
                colorData[4 * index + corner] = color;
                shapeData[4 * index + corner] = new Vector4(radiusDegrees, outlineDegrees, uv.x, uv.y);
            }
            dirty = true;
        }

        // Uploads the per-disc data once per frame.
        public void Apply()
        {
            if (!dirty)
                return;
            discMesh.SetUVs(1, colorData);
            discMesh.SetUVs(2, shapeData);
            dirty = false;
        }

        public Vector2 PanelMetres(Vector2 degrees) => new Vector2(
            distance * Mathf.Tan(degrees.x * Mathf.Deg2Rad), distance * Mathf.Tan(degrees.y * Mathf.Deg2Rad));

        public Vector3 WorldPoint(Vector2 degrees)
        {
            Vector2 metres = PanelMetres(degrees);
            return panel.TransformPoint(new Vector3(metres.x, metres.y, 0f));
        }

        // Where a world-space ray meets the panel, in the same angular coordinates as the discs.
        public bool TryPanelDegrees(Vector3 worldOrigin, Vector3 worldDirection, out Vector2 degrees)
        {
            Vector3 origin = panel.InverseTransformPoint(worldOrigin);
            Vector3 direction = panel.InverseTransformDirection(worldDirection);
            degrees = Vector2.zero;
            if (direction.z <= 1e-6f || origin.z >= 0f)
                return false;
            Vector3 hit = origin + direction * (-origin.z / direction.z);
            degrees = new Vector2(Mathf.Atan(hit.x / distance) * Mathf.Rad2Deg,
                Mathf.Atan(hit.y / distance) * Mathf.Rad2Deg);
            return true;
        }

        public AlignmentRecord Measure(Camera camera, bool stereo)
        {
            Transform eye = camera.transform;
            Vector3 toPanel = panel.position - eye.position;
            return new AlignmentRecord
            {
                timestampUtc = StudyProtocol.UtcNow(), nominalDistanceMetres = distance,
                actualEyeToPanelMetres = toPanel.magnitude,
                angleFromPanelNormalDegrees = Vector3.Angle(panel.forward, toPanel),
                gazeOffsetDegrees = Vector3.Angle(eye.forward, toPanel),
                estimatedMinimumOutlinePixels = EstimateOutlinePixels(camera, stereo, toPanel.magnitude),
                panelPosition = panel.position, panelRotation = panel.rotation, eyePosition = eye.position
            };
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(backgroundMesh);
            UnityEngine.Object.Destroy(discMesh);
            UnityEngine.Object.Destroy(backgroundMaterial);
            UnityEngine.Object.Destroy(discMaterial);
            if (mosaicTexture != null)
                UnityEngine.Object.Destroy(mosaicTexture);
            UnityEngine.Object.Destroy(panel.gameObject);
        }

        private float EstimateOutlinePixels(Camera camera, bool stereo, float actualDistance)
        {
            if (actualDistance <= 0f)
                return 0f;
            float width = stereo ? XRSettings.eyeTextureWidth : camera.pixelWidth;
            float height = stereo ? XRSettings.eyeTextureHeight : camera.pixelHeight;
            float density = ProjectionDensity(camera.projectionMatrix, width, height);
            if (stereo)
                density = Mathf.Min(
                    ProjectionDensity(camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left), width, height),
                    ProjectionDensity(camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right), width, height));
            return .5f * density * distance * Mathf.Tan(outlineDegrees * Mathf.Deg2Rad) / actualDistance;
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

        // Gamma-encoded sRGB is decoded once on the CPU, exactly as on the Profiler panel.
        private static Vector4 RenderRgb(Vector3 srgb, float alpha)
        {
            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                return new Vector4(SearchProtocol.DecodeSrgb(srgb.x), SearchProtocol.DecodeSrgb(srgb.y),
                    SearchProtocol.DecodeSrgb(srgb.z), alpha);
            return new Vector4(srgb.x, srgb.y, srgb.z, alpha);
        }
    }
}
