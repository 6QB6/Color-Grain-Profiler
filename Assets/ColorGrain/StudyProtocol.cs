using System;
using System.Collections.Generic;
using UnityEngine;

namespace ColorGrain
{
    public enum AxisSpace { Rgb, Oklch }

    [Serializable]
    public sealed class StudySettings
    {
        [Min(0.4f)] public float viewingDistanceMetres = 1.25f;
        public float panelWidthDegrees = 26f;
        public float panelHeightDegrees = 17f;
        [Min(0.001f)] public float adjustmentPerSecond = 0.10f;
        [Range(0f, 0.95f)] public float stickDeadzone = 0.20f;
        public string stickBinding = "<XRController>{RightHand}/primary2DAxis/x";
        public string confirmBinding = "<XRController>{RightHand}/primaryButton";
        public string gamutBinding = "<XRController>{RightHand}/secondaryButton";
        public string alignPauseBinding = "<XRController>{LeftHand}/secondaryButton";
        public string confirmLabel = "A";
        public string gamutLabel = "B";
        public string alignPauseLabel = "Y";
        [Tooltip("RGB axis IDs 1-7 to measure. Leave empty for all seven axes (245 trials).")]
        public int[] axisIds = new int[0];
        [Tooltip("OKLCH axis IDs 1-6 (Hue, Chroma, Lightness, H+C, H+L, C+L) to measure. Leave empty for all six (185 trials).")]
        public int[] oklchAxisIds = new int[0];
        [Min(0f)] public float mosaicCyclesPerSecond = 0.045f;
        public Vector2Int mosaicGrid = new Vector2Int(30, 18);
        public int mosaicSeedSalt = 41167;
        public string paletteId = "Hand-picked natural surface approximation v1";
        // Vector3 avoids the Inspector's color-space-dependent color controls.
        public Vector3[] paletteSrgb =
        {
            new Vector3(.17f, .18f, .16f), new Vector3(.29f, .34f, .19f),
            new Vector3(.42f, .52f, .29f), new Vector3(.59f, .63f, .40f),
            new Vector3(.74f, .67f, .49f), new Vector3(.68f, .46f, .29f),
            new Vector3(.46f, .29f, .20f), new Vector3(.40f, .16f, .14f),
            new Vector3(.66f, .29f, .22f), new Vector3(.78f, .47f, .37f),
            new Vector3(.22f, .37f, .40f), new Vector3(.33f, .51f, .62f),
            new Vector3(.53f, .60f, .68f), new Vector3(.52f, .47f, .53f),
            new Vector3(.79f, .76f, .71f), new Vector3(.90f, .87f, .78f)
        };

        public void Validate()
        {
            if (viewingDistanceMetres < .4f || panelWidthDegrees < 14f || panelWidthDegrees > 60f
                || panelHeightDegrees < 16f || panelHeightDegrees > 45f || adjustmentPerSecond <= 0f
                || stickDeadzone < 0f || stickDeadzone >= 1f || mosaicCyclesPerSecond < 0f
                || mosaicGrid.x < 1 || mosaicGrid.y < 1
                || string.IsNullOrWhiteSpace(stickBinding) || string.IsNullOrWhiteSpace(confirmBinding)
                || string.IsNullOrWhiteSpace(gamutBinding) || string.IsNullOrWhiteSpace(alignPauseBinding)
                || string.IsNullOrWhiteSpace(confirmLabel) || string.IsNullOrWhiteSpace(gamutLabel)
                || string.IsNullOrWhiteSpace(alignPauseLabel)
                || string.IsNullOrWhiteSpace(paletteId) || paletteSrgb == null
                || paletteSrgb.Length < 2 || paletteSrgb.Length > 16)
                throw new ArgumentException("Invalid experiment settings. See README for supported values.");

            foreach (Vector3 color in paletteSrgb)
                if (!StudyProtocol.InGamut(color))
                    throw new ArgumentException("Palette components must be in gamma-encoded sRGB [0,1].");

            ValidateAxisIds(axisIds, StudyProtocol.Axes.Length, "RGB axis IDs must be between 1 and 7 and must not repeat.");
            ValidateAxisIds(oklchAxisIds, OklchProtocol.AxisCount,
                "OKLCH axis IDs must be between 1 and 6 and must not repeat.");
        }

        private static void ValidateAxisIds(int[] ids, int count, string message)
        {
            if (ids == null)
                return;
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] < 1 || ids[i] > count)
                    throw new ArgumentException(message);
                for (int j = 0; j < i; j++)
                    if (ids[j] == ids[i])
                        throw new ArgumentException(message);
            }
        }

        // The selected axis IDs of a protocol in ascending order. An empty selection means every axis.
        public int[] SelectedAxisIds(AxisSpace space = AxisSpace.Rgb)
        {
            int[] ids = space == AxisSpace.Oklch ? oklchAxisIds : axisIds;
            if (ids == null || ids.Length == 0)
            {
                var all = new int[space == AxisSpace.Oklch ? OklchProtocol.AxisCount : StudyProtocol.Axes.Length];
                for (int i = 0; i < all.Length; i++)
                    all[i] = i + 1;
                return all;
            }
            var selected = (int[])ids.Clone();
            Array.Sort(selected);
            return selected;
        }
    }

    [Serializable]
    public sealed class TrialSpec
    {
        public AxisSpace axisSpace;
        public string axisName;
        public Vector3 referenceOklch;
        public Vector3 oklchStep;
        public int trialId;
        public int sessionId;
        public int colorId;
        public int axisId;
        public Vector3 referenceSrgb;
        public Vector3 axis;
        public Vector3 unitAxis;
        public float tMin;
        public float tMax;

        public Vector3 ComparisonAt(float t)
        {
            if (axisSpace == AxisSpace.Rgb)
                return referenceSrgb + t * unitAxis;
            return t == 0f ? referenceSrgb : OklchProtocol.ToSrgb(referenceOklch + t * oklchStep);
        }
    }

    [Serializable]
    public sealed class StudyPlan
    {
        public int schemaVersion = StudyProtocol.SchemaVersion;
        public AxisSpace axisSpace;
        public string participantId;
        public string dataMode;
        public int orderingSeed;
        public int mosaicSeed;
        public int trialsPerSession = StudyProtocol.TrialsPerSession;
        public int repeatsPerSide = StudyProtocol.RepeatsPerSide;
        public float innerDiameterDegrees = StudyProtocol.InnerDiameterDegrees;
        public float outerDiameterDegrees = StudyProtocol.OuterDiameterDegrees;
        public float outlineArcminutes = StudyProtocol.OutlineArcminutes;
        public string createdUtc;
        public StudySettings settings;
        public TrialSpec[] trials;
        public int SessionCount => (trials.Length + trialsPerSession - 1) / trialsPerSession;
        public int SessionLength(int sessionId) =>
            Math.Min(trialsPerSession, trials.Length - (sessionId - 1) * trialsPerSession);
    }

    [Serializable]
    public sealed class TrialEvent
    {
        public AxisSpace axisSpace;
        public string axisName;
        public Vector3 comparisonOklch;
        public string participantId;
        public string dataMode;
        public string runId;
        public int sessionId;
        public int trialId;
        public int colorId;
        public int axisId;
        public Vector3 referenceSrgb;
        public Vector3 axis;
        public Vector3 unitAxis;
        public string eventType;
        public int stageIndex;
        public int side;
        public int repetition;
        public float t;
        public Vector3 comparisonSrgb;
        public string timestampUtc;
        public bool gamutBoundaryReached;
        public bool atGamutBoundary;
        public bool valid;
        public float mosaicSeconds;
        public float eyeToPanelMetres;
    }

    [Serializable]
    public sealed class TrialCheckpoint
    {
        public TrialSpec trial;
        public string participantId;
        public string dataMode;
        public int revision;
        public int stageIndex;
        public int repeatsPerSide;
        public float t;
        public float mosaicSeconds;
        public bool reachedPositive;
        public bool reachedNegative;
        public List<TrialEvent> events = new List<TrialEvent>();

        public bool Complete => stageIndex == 2 + 2 * repeatsPerSide;
        public bool IsPreflight => stageIndex < 2;
        public int Side => stageIndex % 2 == 0 ? 1 : -1;
        public int Repetition => IsPreflight ? 0 : (stageIndex - 2) / 2 + 1;
        public Vector3 Comparison => trial.ComparisonAt(t);

        public void Move(float delta)
        {
            t = Mathf.Clamp(t + delta, trial.tMin, trial.tMax);
        }

        public bool RecordBoundary(string runId, float distance)
        {
            int boundary = t >= trial.tMax && !reachedPositive ? 1
                : t <= trial.tMin && !reachedNegative ? -1 : 0;
            if (boundary == 0)
                return false;

            reachedPositive |= boundary > 0;
            reachedNegative |= boundary < 0;
            AddEvent("gamut_boundary", boundary, false, runId, distance);
            return true;
        }

        public bool Respond(bool cannotFind, string runId, float distance, out string feedback)
        {
            feedback = null;
            if (Complete)
                return false;
            if (Side * t < StudyProtocol.MinimumSignedAdjustment)
            {
                feedback = "표시된 방향으로 색을 조절하세요.";
                return false;
            }

            bool atBoundary = Side > 0 ? t >= trial.tMax : t <= trial.tMin;
            if (cannotFind && !atBoundary)
            {
                feedback = "색역 끝까지 조절한 뒤 이 버튼을 누르세요.";
                return false;
            }
            if (!IsPreflight && !cannotFind && atBoundary)
            {
                feedback = "색역 끝입니다. 안쪽에서 확인하거나 찾지 못함을 선택하세요.";
                return false;
            }

            string eventType = IsPreflight
                ? (cannotFind ? "preflight_unbracketed" : "preflight_confirmed")
                : (cannotFind ? "gamut_censored" : "turning_point");
            AddEvent(eventType, Side, !IsPreflight && !cannotFind, runId, distance);
            stageIndex++;
            reachedPositive = false;
            reachedNegative = false;
            return true;
        }

        private void AddEvent(string kind, int side, bool valid, string runId, float distance)
        {
            events.Add(new TrialEvent
            {
                participantId = participantId, dataMode = dataMode, runId = runId,
                axisSpace = trial.axisSpace, axisName = trial.axisName,
                comparisonOklch = trial.axisSpace == AxisSpace.Oklch ? trial.referenceOklch + t * trial.oklchStep : Vector3.zero,
                sessionId = trial.sessionId, trialId = trial.trialId,
                colorId = trial.colorId, axisId = trial.axisId, referenceSrgb = trial.referenceSrgb,
                axis = trial.axis, unitAxis = trial.unitAxis, eventType = kind, stageIndex = stageIndex,
                side = side, repetition = Repetition, t = t, comparisonSrgb = Comparison,
                timestampUtc = StudyProtocol.UtcNow(), gamutBoundaryReached = side > 0 ? reachedPositive : reachedNegative,
                atGamutBoundary = t >= trial.tMax || t <= trial.tMin,
                valid = valid, mosaicSeconds = mosaicSeconds, eyeToPanelMetres = distance
            });
        }
    }

    public static class StudyProtocol
    {
        public const int SchemaVersion = 1;
        public const int TrialsPerSession = 49;
        public const int RepeatsPerSide = 5;
        public const float InnerDiameterDegrees = 5f;
        public const float OuterDiameterDegrees = 10f;
        public const float OutlineArcminutes = 4f;
        public const float MinimumSignedAdjustment = .001f;
        public const float DistanceToleranceMetres = .05f;
        public const float AlignmentToleranceDegrees = 3f;

        public static readonly Vector3[] Axes =
        {
            Vector3.right, Vector3.up, Vector3.forward, new Vector3(1, 1, 1),
            new Vector3(1, 1, -1), new Vector3(1, -1, 1), new Vector3(-1, 1, 1)
        };

        public static List<Vector3> ReferenceColors()
        {
            var colors = new List<Vector3>(35);
            AddLattice(colors, new[] { .2f, .5f, .8f });
            AddLattice(colors, new[] { .35f, .65f });
            return colors;
        }

        private static void AddLattice(List<Vector3> colors, float[] values)
        {
            foreach (float red in values)
                foreach (float green in values)
                    foreach (float blue in values)
                        colors.Add(new Vector3(red, green, blue));
        }

        public static StudyPlan MakePlan(string participant, string mode, StudySettings settings, AxisSpace space = AxisSpace.Rgb)
        {
            int seed = StableSeed(participant);
            var random = new StableRandom(seed);
            List<Vector3> colors = ReferenceColors();
            int[] axisIds = settings.SelectedAxisIds(space);
            var trials = new List<TrialSpec>(colors.Count * axisIds.Length);
            for (int colorId = 0; colorId < colors.Count; colorId++)
            {
                Vector3 color = colors[colorId];
                foreach (int axisId in axisIds)
                {
                    // Hue and chroma have no direction at a gray reference.
                    if (space == AxisSpace.Oklch && OklchProtocol.IsNeutral(color) && axisId != OklchProtocol.LightnessAxis)
                        continue;
                    trials.Add(MakeTrial(color, colorId + 1, axisId, space));
                }
            }

            for (int i = trials.Count - 1; i > 0; i--)
            {
                int j = random.NextIndex(i + 1);
                (trials[i], trials[j]) = (trials[j], trials[i]);
            }
            for (int i = 0; i < trials.Count; i++)
            {
                trials[i].trialId = i + 1;
                trials[i].sessionId = i / TrialsPerSession + 1;
            }

            return new StudyPlan
            {
                schemaVersion = space == AxisSpace.Oklch ? 2 : SchemaVersion, axisSpace = space,
                participantId = participant, dataMode = mode, settings = settings,
                orderingSeed = seed, mosaicSeed = StableSeed(participant + "/" + settings.mosaicSeedSalt) & 0x00ffffff,
                createdUtc = UtcNow(), trials = trials.ToArray()
            };
        }

        public static TrialSpec MakeTrial(Vector3 color, int colorId, int axisId, AxisSpace space = AxisSpace.Rgb)
        {
            if (space == AxisSpace.Oklch)
                return OklchProtocol.MakeTrial(color, colorId, axisId);

            Vector3 axis = Axes[axisId - 1];
            Vector3 unit = axis.normalized;
            float lower = float.NegativeInfinity;
            float upper = float.PositiveInfinity;
            for (int channel = 0; channel < 3; channel++)
            {
                if (unit[channel] == 0f)
                    continue;
                float a = -color[channel] / unit[channel];
                float b = (1f - color[channel]) / unit[channel];
                lower = Mathf.Max(lower, Mathf.Min(a, b));
                upper = Mathf.Min(upper, Mathf.Max(a, b));
            }
            // Move an interval endpoint inward only if floating-point arithmetic put it outside RGB.
            if (!InGamut(color + lower * unit))
                lower *= .9999999f;
            if (!InGamut(color + upper * unit))
                upper *= .9999999f;

            return new TrialSpec
            {
                colorId = colorId, axisId = axisId, referenceSrgb = color, axis = axis,
                unitAxis = unit, tMin = lower, tMax = upper
            };
        }

        public static bool InGamut(Vector3 c) =>
            c.x >= 0f && c.x <= 1f && c.y >= 0f && c.y <= 1f && c.z >= 0f && c.z <= 1f;

        public static float AngularDiameter(float metres, float degrees) =>
            2f * metres * Mathf.Tan(.5f * degrees * Mathf.Deg2Rad);

        public static float OutlineWidth(float metres)
        {
            float innerAngle = InnerDiameterDegrees * .5f;
            return metres * (Mathf.Tan((innerAngle + OutlineArcminutes / 60f) * Mathf.Deg2Rad)
                - Mathf.Tan(innerAngle * Mathf.Deg2Rad));
        }

        // IEC 61966-2-1 decoding from gamma-encoded sRGB to linear light.
        public static float DecodeSrgb(float channel) => channel <= .04045f
            ? channel / 12.92f : Mathf.Pow((channel + .055f) / 1.055f, 2.4f);

        public static float EncodeSrgb(float linear) => linear <= .0031308f
            ? linear * 12.92f : 1.055f * Mathf.Pow(linear, 1f / 2.4f) - .055f;

        public static string UtcNow() => DateTime.UtcNow.ToString("O");

        private static int StableSeed(string text)
        {
            unchecked
            {
                uint hash = 2166136261u;
                foreach (char value in text)
                    hash = (hash ^ value) * 16777619u;
                return (int)(hash == 0 ? 1u : hash);
            }
        }

        private struct StableRandom
        {
            private uint state;
            public StableRandom(int seed) => state = unchecked((uint)seed);

            private uint Next()
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return state;
            }

            public int NextIndex(int count)
            {
                uint limit = uint.MaxValue - uint.MaxValue % (uint)count;
                uint value;
                do { value = Next(); } while (value > limit);
                return (int)((value - 1) % (uint)count);
            }
        }
    }
}
