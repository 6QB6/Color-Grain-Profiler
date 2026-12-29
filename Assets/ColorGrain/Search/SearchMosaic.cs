using System;
using UnityEngine;

namespace ColorGrain.Search
{
    [Serializable]
    public sealed class SearchBackgroundRecord
    {
        public string kind;
        public string paletteId;
        public Vector2Int grid;
        public int seed;
        public float outlineArcminutes;
        public float outlineDarkness;
        public int textureWidth;
        public int textureHeight;
        // Linear-light mean of the whole pattern, gamma-encoded. Slightly darker than the uniform
        // background because of the cell borders.
        public Vector3 meanSrgb;
        public float surroundInnerDegrees;
        public float surroundOuterDegrees;
        // Linear-light mean of the pattern in a ring around each disc, gamma-encoded, in itemId order.
        public Vector3[] itemSurroundSrgb;
    }

    // Static Voronoi mosaic for the optional patterned background. It is a pure function of the
    // settings and the palette, so every participant of a study sees the same pattern. The cells
    // follow the Profiler's mosaic shader frozen at time zero.
    public static class SearchMosaic
    {
        public sealed class Image
        {
            public int width;
            public int height;
            // Gamma-encoded sRGB. Row 0 is the bottom edge of the panel.
            public Color32[] pixels;
            public Vector3 meanSrgb;
        }

        public static Image Render(SearchSettings settings, Vector3[] paletteSrgb, float viewingDistanceMetres)
        {
            if (paletteSrgb == null || paletteSrgb.Length < 2)
                throw new ArgumentException("The mosaic needs at least two palette colors.");
            float panelWidth = StudyProtocol.AngularDiameter(viewingDistanceMetres, settings.panelWidthDegrees);
            float panelHeight = StudyProtocol.AngularDiameter(viewingDistanceMetres, settings.panelHeightDegrees);
            int columns = settings.mosaicGrid.x;
            int rows = settings.mosaicGrid.y;
            int width = settings.mosaicTextureWidth;
            int height = Mathf.Max(1, Mathf.RoundToInt(width * panelHeight / panelWidth));

            // One site and one color per cell, with a ring of cells around the panel.
            int stride = columns + 2;
            var siteX = new float[stride * (rows + 2)];
            var siteY = new float[siteX.Length];
            var cellLinear = new Vector3[siteX.Length];
            uint count = (uint)paletteSrgb.Length;
            for (int cy = -1; cy <= rows; cy++)
                for (int cx = -1; cx <= columns; cx++)
                {
                    uint seed = Hash(unchecked((uint)cx * 73856093u ^ (uint)cy * 19349663u ^ (uint)settings.mosaicSeed));
                    int index = (cy + 1) * stride + cx + 1;
                    siteX[index] = cx + .5f + .25f * Mathf.Sin(2f * Mathf.PI * Unit(seed));
                    siteY[index] = cy + .5f + .25f * Mathf.Sin(2f * Mathf.PI * Unit(Hash(seed)));
                    uint first = Hash(seed ^ 0x9e3779b9u) % count;
                    uint second = (first + 1u + Hash(seed ^ 0x85ebca6bu) % (count - 1u)) % count;
                    float blend = .5f - .5f * Mathf.Cos(2f * Mathf.PI * Unit(Hash(seed ^ 0xc2b2ae35u)));
                    cellLinear[index] = Vector3.Lerp(Linear(paletteSrgb[first]), Linear(paletteSrgb[second]), blend);
                }

            // Cells are close to square, so one scale converts the border width to grid units.
            float cellMetres = .5f * (panelWidth / columns + panelHeight / rows);
            float fade = viewingDistanceMetres * Mathf.Tan(settings.mosaicOutlineArcminutes / 60f * Mathf.Deg2Rad)
                / cellMetres;
            var pixels = new Color32[width * height];
            double sumR = 0, sumG = 0, sumB = 0;
            for (int y = 0; y < height; y++)
            {
                float py = (y + .5f) / height * rows;
                int baseY = Mathf.Min(rows - 1, (int)py);
                for (int x = 0; x < width; x++)
                {
                    float px = (x + .5f) / width * columns;
                    int baseX = Mathf.Min(columns - 1, (int)px);
                    float nearest = float.PositiveInfinity, next = float.PositiveInfinity;
                    int nearestIndex = 0, nextIndex = 0;
                    for (int dy = 0; dy <= 2; dy++)
                    {
                        int row = (baseY + dy) * stride + baseX;
                        for (int dx = 0; dx <= 2; dx++)
                        {
                            int index = row + dx;
                            float ex = px - siteX[index], ey = py - siteY[index];
                            float squared = ex * ex + ey * ey;
                            if (squared < nearest)
                            {
                                next = nearest;
                                nextIndex = nearestIndex;
                                nearest = squared;
                                nearestIndex = index;
                            }
                            else if (squared < next)
                            {
                                next = squared;
                                nextIndex = index;
                            }
                        }
                    }

                    // Distance to the border shared with the next nearest cell, in grid units.
                    float gapX = siteX[nextIndex] - siteX[nearestIndex], gapY = siteY[nextIndex] - siteY[nearestIndex];
                    float toBorder = (next - nearest) / (2f * Mathf.Sqrt(gapX * gapX + gapY * gapY));
                    float outline = fade > 0f ? settings.mosaicOutlineDarkness * Mathf.Clamp01(1f - toBorder / fade) : 0f;
                    Vector3 linear = cellLinear[nearestIndex] * (1f - outline);
                    sumR += linear.x;
                    sumG += linear.y;
                    sumB += linear.z;
                    pixels[y * width + x] = new Color32(Encode(linear.x), Encode(linear.y), Encode(linear.z), 255);
                }
            }

            double scale = 1.0 / pixels.Length;
            return new Image
            {
                width = width, height = height, pixels = pixels,
                meanSrgb = new Vector3(SearchProtocol.EncodeSrgb((float)(sumR * scale)),
                    SearchProtocol.EncodeSrgb((float)(sumG * scale)), SearchProtocol.EncodeSrgb((float)(sumB * scale)))
            };
        }

        // Linear-light mean of the pattern in a ring around a point, gamma-encoded. Positions use the
        // plan's mapping: panel metres = distance * tan(degrees) on each axis.
        public static Vector3 SurroundSrgb(Image image, SearchSettings settings, Vector2 centreDegrees,
            float innerDegrees, float outerDegrees)
        {
            const int Rings = 6, Spokes = 48;
            float halfWidth = Mathf.Tan(.5f * settings.panelWidthDegrees * Mathf.Deg2Rad);
            float halfHeight = Mathf.Tan(.5f * settings.panelHeightDegrees * Mathf.Deg2Rad);
            Vector3 sum = Vector3.zero;
            int samples = 0;
            for (int ring = 0; ring < Rings; ring++)
            {
                float radius = Mathf.Lerp(innerDegrees, outerDegrees, (ring + .5f) / Rings);
                for (int spoke = 0; spoke < Spokes; spoke++)
                {
                    float angle = 2f * Mathf.PI * (spoke + .5f) / Spokes;
                    float u = .5f + .5f * Mathf.Tan((centreDegrees.x + radius * Mathf.Cos(angle)) * Mathf.Deg2Rad) / halfWidth;
                    float v = .5f + .5f * Mathf.Tan((centreDegrees.y + radius * Mathf.Sin(angle)) * Mathf.Deg2Rad) / halfHeight;
                    if (u < 0f || u >= 1f || v < 0f || v >= 1f)
                        continue;
                    Color32 pixel = image.pixels[(int)(v * image.height) * image.width + (int)(u * image.width)];
                    sum += Linear(new Vector3(pixel.r / 255f, pixel.g / 255f, pixel.b / 255f));
                    samples++;
                }
            }
            if (samples == 0)
                return image.meanSrgb;
            sum /= samples;
            return new Vector3(SearchProtocol.EncodeSrgb(sum.x), SearchProtocol.EncodeSrgb(sum.y),
                SearchProtocol.EncodeSrgb(sum.z));
        }

        public static SearchBackgroundRecord Describe(Image image, SearchPlan plan)
        {
            SearchSettings settings = plan.settings;
            float inner = .5f * settings.MaxDiscDiameterDegrees + settings.outlineArcminutes / 60f;
            float outer = inner + .5f * settings.discDiameterDegrees;
            var surround = new Vector3[plan.items.Length];
            for (int i = 0; i < surround.Length; i++)
                surround[i] = SurroundSrgb(image, settings,
                    new Vector2(plan.items[i].xDegrees, plan.items[i].yDegrees), inner, outer);
            return new SearchBackgroundRecord
            {
                kind = plan.backgroundKind, paletteId = plan.paletteId, grid = settings.mosaicGrid,
                seed = settings.mosaicSeed, outlineArcminutes = settings.mosaicOutlineArcminutes,
                outlineDarkness = settings.mosaicOutlineDarkness, textureWidth = image.width,
                textureHeight = image.height, meanSrgb = image.meanSrgb, surroundInnerDegrees = inner,
                surroundOuterDegrees = outer, itemSurroundSrgb = surround
            };
        }

        private static Vector3 Linear(Vector3 srgb) => new Vector3(SearchProtocol.DecodeSrgb(srgb.x),
            SearchProtocol.DecodeSrgb(srgb.y), SearchProtocol.DecodeSrgb(srgb.z));

        private static byte Encode(float linear) =>
            (byte)Mathf.Clamp(Mathf.RoundToInt(255f * SearchProtocol.EncodeSrgb(linear)), 0, 255);

        private static uint Hash(uint value)
        {
            value ^= value >> 16;
            value *= 0x7feb352du;
            value ^= value >> 15;
            value *= 0x846ca68bu;
            return value ^ (value >> 16);
        }

        private static float Unit(uint value) => (value & 0x00ffffffu) / 16777216f;
    }
}
