using System;
using UnityEngine;

namespace ColorGrain
{
    internal static class OklchProtocol
    {
        // Local orthonormal coordinates in order: hue tangent, chroma, lightness.
        private static readonly Vector3[] Axes =
        {
            Vector3.right, Vector3.up, Vector3.forward,
            new Vector3(1, 1, 0), new Vector3(1, 0, 1), new Vector3(0, 1, 1)
        };
        private static readonly string[] Names = { "Hue", "Chroma", "Lightness", "H+C", "H+L", "C+L" };
        public const int AxisCount = 6;
        public const int LightnessAxis = 3;

        public static bool IsNeutral(Vector3 rgb) => rgb.x == rgb.y && rgb.y == rgb.z;

        public static TrialSpec MakeTrial(Vector3 rgb, int colorId, int axisId)
        {
            Vector3 center = FromSrgb(rgb);
            Vector3 axis = Axes[axisId - 1];
            Vector3 unit = axis.normalized;
            if (IsNeutral(rgb) && axisId != LightnessAxis)
                throw new ArgumentException("Neutral colors support only Lightness.");

            // In Oklab, local motion along hue has length C times the change in radians.
            var step = new Vector3(unit.z, unit.y, unit.x == 0f ? 0f : unit.x / center.y);
            return new TrialSpec
            {
                axisSpace = AxisSpace.Oklch, axisName = Names[axisId - 1],
                colorId = colorId, axisId = axisId, referenceSrgb = rgb,
                referenceOklch = center, oklchStep = step, axis = axis, unitAxis = unit,
                tMin = -FindLimit(center, -step), tMax = FindLimit(center, step)
            };
        }

        public static Vector3 ToSrgb(Vector3 lch)
        {
            Vector3 linear = ToLinearRgb(lch);
            return new Vector3(Encode(linear.x), Encode(linear.y), Encode(linear.z));
        }

        private static Vector3 FromSrgb(Vector3 rgb)
        {
            double r = Decode(rgb.x);
            double g = Decode(rgb.y);
            double b = Decode(rgb.z);
            if (IsNeutral(rgb))
                return new Vector3((float)Math.Pow(r, 1.0 / 3.0), 0f, 0f);

            double l = Math.Pow(.4122214708 * r + .5363325363 * g + .0514459929 * b, 1.0 / 3.0);
            double m = Math.Pow(.2119034982 * r + .6806995451 * g + .1073969566 * b, 1.0 / 3.0);
            double s = Math.Pow(.0883024619 * r + .2817188376 * g + .6299787005 * b, 1.0 / 3.0);
            double a = 1.9779984951 * l - 2.4285922050 * m + .4505937099 * s;
            double yellow = .0259040371 * l + .7827717662 * m - .8086757660 * s;
            return new Vector3((float)(.2104542553 * l + .7936177850 * m - .0040720468 * s),
                (float)Math.Sqrt(a * a + yellow * yellow), (float)Math.Atan2(yellow, a));
        }

        private static Vector3 ToLinearRgb(Vector3 lch)
        {
            double a = lch.y * Math.Cos(lch.z);
            double b = lch.y * Math.Sin(lch.z);
            double l = Cube(lch.x + .3963377774 * a + .2158037573 * b);
            double m = Cube(lch.x - .1055613458 * a - .0638541728 * b);
            double s = Cube(lch.x - .0894841775 * a - 1.2914855480 * b);
            return new Vector3((float)(4.0767416621 * l - 3.3077115913 * m + .2309699292 * s),
                (float)(-1.2684380046 * l + 2.6097574011 * m - .3413193965 * s),
                (float)(-.0041960863 * l - .7034186147 * m + 1.7076147010 * s));
        }

        private static float FindLimit(Vector3 center, Vector3 step)
        {
            float limit = float.PositiveInfinity;
            if (step.x != 0f)
                limit = Mathf.Min(limit, ((step.x > 0f ? 1f : 0f) - center.x) / step.x);
            if (step.y != 0f)
                limit = Mathf.Min(limit, ((step.y > 0f ? .5f : 0f) - center.y) / step.y);
            if (step.z != 0f)
                limit = Mathf.Min(limit, Mathf.PI / Mathf.Abs(step.z));

            // Search outward from the reference before refining a gamut exit.
            int segments = Math.Max(1, (int)Math.Ceiling(limit / .0005f));
            float inside = 0f;
            for (int i = 1; i <= segments; i++)
            {
                float probe = limit * i / segments;
                if (IsDisplayable(center + probe * step))
                {
                    inside = probe;
                    continue;
                }
                float outside = probe;
                for (int iteration = 0; iteration < 24; iteration++)
                {
                    float halfway = (inside + outside) * .5f;
                    if (IsDisplayable(center + halfway * step))
                        inside = halfway;
                    else
                        outside = halfway;
                }
                break;
            }
            return inside;
        }

        private static bool IsDisplayable(Vector3 lch) =>
            lch.y >= 0f && StudyProtocol.InGamut(ToLinearRgb(lch));

        private static double Cube(double x) => x * x * x;
        private static double Decode(float channel) => channel <= .04045
            ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);
        private static float Encode(float channel) => channel <= .0031308
            ? (float)(12.92 * channel) : (float)(1.055 * Math.Pow(channel, 1.0 / 2.4) - .055);
    }
}
