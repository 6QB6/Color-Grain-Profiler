using System;
using System.Collections.Generic;
using UnityEngine;

namespace ColorGrain.Search
{
    public enum SearchBackground { Uniform = 0, Mosaic = 1 }

    // Step: a target fades in quickly to one of several fixed sizes and stays there.
    // Ramp: a target grows at a constant rate from nothing to the largest size.
    public enum TargetProfile { Step = 0, Ramp = 1 }

    // Open-loop foraging search. Nothing here depends on gaze: the whole stimulus
    // is a function of the plan and the task clock.
    [Serializable]
    public sealed class SearchSettings
    {
        [Header("Layout (visual angle from the aligned eye position)")]
        public float panelWidthDegrees = 40f;
        public float panelHeightDegrees = 28f;
        public float discDiameterDegrees = 2.2f;
        public float outlineArcminutes = 4f;
        public float gridPitchDegrees = 4.4f;
        public int[] rowCounts = { 9, 8, 9, 8, 9, 8, 9 };
        public float positionJitterDegrees = .3f;

        [Header("Background")]
        [Tooltip("Uniform: the linear-light mean of the Profiler palette. Mosaic: a static Voronoi pattern of "
            + "that palette. Use one choice for every participant of a study.")]
        public SearchBackground background = SearchBackground.Uniform;
        [Tooltip("Voronoi cells across and down the panel.")]
        public Vector2Int mosaicGrid = new Vector2Int(38, 26);
        public int mosaicSeed = 41167;
        [Tooltip("Distance from a cell border over which its dark line fades out, in arcminutes at the panel "
            + "centre. The Profiler fades over one display pixel, about 2.4 arcminutes on Quest 3. Zero removes the lines.")]
        public float mosaicOutlineArcminutes = 2.4f;
        [Range(0f, 1f)] public float mosaicOutlineDarkness = .65f;
        [Tooltip("Width in pixels of the mosaic texture, which is rendered once at start-up.")]
        public int mosaicTextureWidth = 2048;

        [Header("Color")]
        [Tooltip("Space of the adjustment axis. Use the protocol of the Profiler run that supplies the reference radii.")]
        public AxisSpace axisSpace = AxisSpace.Oklch;
        [Tooltip("Axis ID in that space. OKLCH: 1 Hue, 2 Chroma, 3 Lightness, 4 H+C, 5 H+L, 6 C+L. "
            + "RGB: 1-7 in StudyProtocol.Axes order. All color targets lie on this one axis.")]
        public int axisId = 1;
        [Tooltip("Reference color IDs 1-35. Leave empty for every color the axis supports: "
            + "the 30 chromatic colors on OKLCH axes other than Lightness, otherwise all 35.")]
        public int[] colorIds = new int[0];
        [Tooltip("Step targets only. Target offsets as multiples of the reference radius for the current color.")]
        public float[] colorMultiples = { .3f, .5f, .75f, 1f, 1.5f, 2f };
        [Tooltip("Non-target discs keep a fixed offset drawn from +/- this multiple.")]
        public float backgroundMultipleRange = .1f;
        [Tooltip("RGB radius in sRGB units for every color when reference_radii.json is absent.")]
        public float defaultReferenceRadius = .06f;
        [Tooltip("OKLCH radius in local Oklab distance for every color when reference_radii.json is absent.")]
        public float defaultOklchReferenceRadius = .025f;
        [Range(.1f, 1f)] public float gamutFraction = .95f;

        [Header("Size control targets")]
        [Range(0f, .5f)] public float sizeTargetFraction = .12f;
        [Tooltip("Step targets only. Fractional diameter increases.")]
        public float[] sizeIncrements = { .06f, .10f, .15f };

        [Header("Target time course")]
        [Tooltip("Ramp: a target grows at a constant rate to Ramp Max Multiple over one of Ramp Seconds and holds "
            + "for Ramp Hold Seconds. Step: a target fades in over Fade In Seconds to one of Color Multiples and "
            + "holds for Hold Seconds. Both return over Fade Out Seconds. Use one choice for every participant of a study.")]
        public TargetProfile targetProfile = TargetProfile.Ramp;
        [Tooltip("Ramp only. Seconds a ramp takes from zero to Ramp Max Multiple. Consecutive targets use every "
            + "value once, in random order, before one repeats.")]
        public float[] rampSeconds = { 4f, 8f };
        [Tooltip("Ramp only. Multiple of the reference radius at the end of a ramp.")]
        public float rampMaxMultiple = 2f;
        [Tooltip("Ramp only. Seconds a target stays at its peak after a full ramp.")]
        public float rampHoldSeconds = 2f;
        [Tooltip("Ramp only. A ramp stops at the gamut limit of its color and holds there. A side of a color "
            + "that cannot reach this multiple gets no targets.")]
        public float rampMinPeakMultiple = .75f;
        [Tooltip("Ramp only. Fractional diameter increase of a size target at the end of its ramp.")]
        public float rampSizeIncrement = .15f;

        [Header("Found-it response (recorded only: the display never reacts)")]
        [Tooltip("Controller buttons the participant presses on finding a target, without aiming. "
            + "Leave empty to run without a response.")]
        public string[] responseBindings =
        {
            "<XRController>{RightHand}/triggerPressed", "<XRController>{LeftHand}/triggerPressed"
        };

        [Header("Schedule")]
        [Tooltip("Step targets only.")]
        public float fadeInSeconds = 1f;
        [Tooltip("Step targets only.")]
        public float holdSeconds = 8f;
        public float fadeOutSeconds = 1f;
        public float onsetGapMinSeconds = 1.6f;
        public float onsetGapMaxSeconds = 2.4f;
        public float colorTransitionSeconds = 1f;
        [Tooltip("The array fades in over this time before the task clock starts or resumes.")]
        public float arrayFadeSeconds = 1f;
        public float maxColorStepSrgb = .6f;
        public float minTargetSeparationDegrees = 6f;
        public float itemReuseLockoutSeconds = 6f;
        public float mainSeconds = 600f;
        [Tooltip("Planned break inside the main task. Zero or less disables it.")]
        public float pauseAtSeconds = 300f;
        public float practiceSeconds = 60f;
        public int practiceColorCount = 4;
        [Tooltip("Step targets only. Practice with ramp targets uses the ramps of the main task.")]
        public float[] practiceMultiples = { 1.5f, 2.5f };

        [Header("Gaze validation and head synchronization")]
        public float validationHalfWidthDegrees = 16f;
        public float validationHalfHeightDegrees = 10f;
        public float validationDotDegrees = .6f;
        public float validationDotSeconds = 1.5f;
        public float validationFadeSeconds = .3f;
        public float headSyncSeconds = 5f;

        [Header("Neon Companion (optional)")]
        [Tooltip("IP address of the Companion phone. Leave empty to use the gaze source's device, if any.")]
        public string neonHost = "";
        public int neonHttpPort = 8080;
        public int neonTimeEchoPort = 12321;
        public float clockSyncIntervalSeconds = 15f;

        [Header("Logging")]
        public float flushIntervalSeconds = 5f;
        public float longFrameMilliseconds = 12f;

        public bool Ramp => targetProfile == TargetProfile.Ramp;
        // Life of a step target.
        public float TargetLifeSeconds => fadeInSeconds + holdSeconds + fadeOutSeconds;
        // Life of a ramp target. It does not depend on where the ramp stops.
        public float RampLifeSeconds(float ramp) => ramp + rampHoldSeconds + fadeOutSeconds;
        public float MinTargetLifeSeconds => Ramp ? RampLifeSeconds(Mathf.Min(rampSeconds)) : TargetLifeSeconds;
        public float MaxTargetLifeSeconds => Ramp ? RampLifeSeconds(Mathf.Max(rampSeconds)) : TargetLifeSeconds;
        public float DefaultRadius => axisSpace == AxisSpace.Oklch ? defaultOklchReferenceRadius : defaultReferenceRadius;
        public int AxisCount => axisSpace == AxisSpace.Oklch ? OklchProtocol.AxisCount : StudyProtocol.Axes.Length;
        public float MaxDiscDiameterDegrees
        {
            get
            {
                float increment = Ramp ? rampSizeIncrement : 0f;
                if (!Ramp)
                    foreach (float value in sizeIncrements)
                        increment = Mathf.Max(increment, value);
                return discDiameterDegrees * (1f + increment);
            }
        }

        public void Validate()
        {
            bool ok = panelWidthDegrees > 0f && panelWidthDegrees <= 90f && panelHeightDegrees > 0f
                && panelHeightDegrees <= 70f && discDiameterDegrees > 0f && outlineArcminutes >= 0f
                && gridPitchDegrees > discDiameterDegrees && rowCounts != null && rowCounts.Length > 0
                && positionJitterDegrees >= 0f && (axisSpace == AxisSpace.Rgb || axisSpace == AxisSpace.Oklch)
                && axisId >= 1 && axisId <= AxisCount
                && colorMultiples != null && colorMultiples.Length > 0 && backgroundMultipleRange >= 0f
                && defaultReferenceRadius > 0f && defaultOklchReferenceRadius > 0f
                && gamutFraction > 0f && gamutFraction <= 1f
                && sizeTargetFraction >= 0f && sizeTargetFraction < 1f && sizeIncrements != null
                && (sizeTargetFraction == 0f || sizeIncrements.Length > 0)
                && fadeInSeconds > 0f && holdSeconds >= 0f && fadeOutSeconds > 0f
                && onsetGapMinSeconds > 0f && onsetGapMaxSeconds >= onsetGapMinSeconds
                && colorTransitionSeconds > 0f && arrayFadeSeconds >= 0f && minTargetSeparationDegrees >= 0f
                && itemReuseLockoutSeconds >= 0f && mainSeconds > 0f && pauseAtSeconds < mainSeconds
                && practiceSeconds > 0f && practiceColorCount >= 1 && practiceMultiples != null
                && practiceMultiples.Length > 0 && validationDotDegrees > 0f && validationDotSeconds > 0f
                && validationFadeSeconds >= 0f && headSyncSeconds >= 0f && neonHttpPort > 0
                && neonTimeEchoPort > 0 && clockSyncIntervalSeconds > 0f && flushIntervalSeconds > 0f
                && longFrameMilliseconds > 0f
                && (background == SearchBackground.Uniform || background == SearchBackground.Mosaic)
                && mosaicGrid.x >= 2 && mosaicGrid.x <= 256 && mosaicGrid.y >= 2 && mosaicGrid.y <= 256
                && mosaicOutlineArcminutes >= 0f && mosaicOutlineDarkness >= 0f && mosaicOutlineDarkness <= 1f
                && mosaicTextureWidth >= 256 && mosaicTextureWidth <= 4096 && responseBindings != null
                && (targetProfile == TargetProfile.Step || targetProfile == TargetProfile.Ramp)
                && rampSeconds != null && rampSeconds.Length > 0 && rampSeconds.Length <= 8
                && rampHoldSeconds >= 0f && rampSizeIncrement > 0f;
            if (!ok)
                throw new ArgumentException("Invalid search settings. See README for supported values.");
            if (Ramp && (!(rampMinPeakMultiple > backgroundMultipleRange) || !(rampMaxMultiple >= rampMinPeakMultiple)))
                throw new ArgumentException("The smallest ramp peak must exceed the background range "
                    + "and must not exceed the ramp's largest multiple.");
            // A ramp starts at the disc's own offset, so it can take this much longer than its nominal duration.
            if (Ramp && rampHoldSeconds * rampMaxMultiple < Mathf.Max(rampSeconds) * backgroundMultipleRange)
                throw new ArgumentException("Ramp Hold Seconds is too short for the background range.");
            for (int i = 0; i < rampSeconds.Length; i++)
            {
                if (!(rampSeconds[i] > 0f))
                    throw new ArgumentException("Ramp durations must be positive.");
                for (int j = 0; j < i; j++)
                    if (rampSeconds[j] == rampSeconds[i])
                        throw new ArgumentException("Ramp durations must not repeat.");
            }

            foreach (int count in rowCounts)
                if (count < 1)
                    throw new ArgumentException("Every disc row needs at least one disc.");
            foreach (string binding in responseBindings)
                if (string.IsNullOrWhiteSpace(binding))
                    throw new ArgumentException("Response bindings must not be blank.");
            foreach (float multiple in colorMultiples)
                if (multiple <= backgroundMultipleRange)
                    throw new ArgumentException("Color target multiples must exceed the background range.");
            foreach (float multiple in practiceMultiples)
                if (multiple <= backgroundMultipleRange)
                    throw new ArgumentException("Practice multiples must exceed the background range.");
            foreach (float increment in sizeIncrements)
                if (increment <= 0f)
                    throw new ArgumentException("Size increments must be positive.");
            if (colorIds != null)
            {
                List<Vector3> colors = StudyProtocol.ReferenceColors();
                for (int i = 0; i < colorIds.Length; i++)
                {
                    if (colorIds[i] < 1 || colorIds[i] > colors.Count)
                        throw new ArgumentException("Color IDs must be between 1 and 35.");
                    if (!SearchProtocol.SupportsColor(this, colors[colorIds[i] - 1]))
                        throw new ArgumentException("Gray reference colors have no hue or chroma direction. "
                            + "Remove them from Color IDs or use the Lightness axis.");
                    for (int j = 0; j < i; j++)
                        if (colorIds[j] == colorIds[i])
                            throw new ArgumentException("Color IDs must not repeat.");
                }
            }
        }
    }

    [Serializable]
    public sealed class SearchItem
    {
        public int itemId;
        public float xDegrees;
        public float yDegrees;
        public int region;
        // Fixed offset of this disc when it is not a target, as a multiple of the reference radius.
        public float backgroundMultiple;
    }

    [Serializable]
    public sealed class ColorBlock
    {
        public int blockId;
        public int colorId;
        public Vector3 referenceSrgb;
        // OKLCH axes only, as in the Profiler plan: (L, C, H in radians) and the change per unit of t.
        public Vector3 referenceOklch;
        public Vector3 oklchStep;
        // Reference radius and gamut interval in units of t: sRGB distance for RGB axes and
        // local Oklab distance for OKLCH axes.
        public float radius;
        public float tMin;
        public float tMax;
        public float startSeconds;
        // The base color moves to the next block's color between here and endSeconds.
        public float transitionStartSeconds;
        public float endSeconds;
    }

    [Serializable]
    public sealed class SearchTarget
    {
        public int targetId;
        public string kind;
        public int itemId;
        public float onsetSeconds;
        public float endSeconds;
        // Signed multiple of the reference radius along the axis at the target's peak. Zero for size targets.
        public float signedMultiple;
        // Fractional diameter increase at the target's peak. Zero for color targets.
        public float sizeIncrement;
        // The change rises to its peak over riseSeconds, stays for holdSeconds and returns over
        // fallSeconds. The rise is a smoothstep for step targets and linear for ramp targets.
        public float riseSeconds;
        public float holdSeconds;
        public float fallSeconds;
        // Ramp targets: seconds a ramp from zero to rampMaxMultiple (or rampSizeIncrement) takes. A
        // color ramp rises at that rate from its disc's own offset to its peak, so riseSeconds differs
        // a little from rampSeconds and is shorter when the ramp stops at a gamut limit. Zero for step targets.
        public float rampSeconds;
        // Block and color that contain the middle of the rise and plateau (ramp targets) or of the plateau (step targets).
        public int blockId;
        public int colorId;
        public bool separationRelaxed;
    }

    [Serializable]
    public sealed class SearchExclusion
    {
        public int colorId;
        public float signedMultiple;
        public string reason;
    }

    [Serializable]
    public sealed class SearchPhasePlan
    {
        public string phase;
        public int seed;
        public float durationSeconds;
        public float pauseAtSeconds;
        public float worstColorStepSrgb;
        public float[] multiples;
        public ColorBlock[] blocks;
        public SearchTarget[] targets;
        public SearchExclusion[] exclusions;
    }

    [Serializable]
    public sealed class SearchPlan
    {
        public int schemaVersion = SearchProtocol.SchemaVersion;
        public string participantId;
        public string dataMode;
        public string runId;
        public int runIndex;
        public string createdUtc;
        public string applicationVersion;
        public float viewingDistanceMetres;
        public string positionMapping = "panel metres = distance * tan(degrees), per axis, from the aligned eye position";
        public string colorSpace = "gamma-encoded sRGB [0,1]";
        public AxisSpace axisSpace;
        public int axisId;
        public string axisName;
        // RGB axes: direction in sRGB. OKLCH axes: direction in local (hue tangent, chroma, lightness).
        public Vector3 axis;
        public Vector3 unitAxis;
        public string offsetModel;
        public string radiusUnits;
        public string paletteId;
        // "ramp" or "step". The time course of each target is listed with the target.
        public string targetProfile;
        // "uniform" or "mosaic". backgroundSrgb is the uniform color and the linear-light mean of the mosaic cells.
        public string backgroundKind;
        public Vector3 backgroundSrgb;
        // What the participant was asked to press on finding a target. Empty when no response is collected.
        public string[] responseBindings;
        public string radiiSource;
        public float[] referenceRadii;
        public SearchSettings settings;
        public SearchItem[] items;
        public Vector2[] validationPointsDegrees;
        public SearchPhasePlan practice;
        public SearchPhasePlan main;
    }

    public static class SearchProtocol
    {
        public const int SchemaVersion = 3;
        public const string ColorTarget = "color";
        public const string SizeTarget = "size";
        public const int RegionColumns = 3;
        public const int RegionRows = 2;
        private const int ColorOrderAttempts = 400;
        // A ramp deck holds the two sides of the axis.
        private static readonly float[] RampSides = { 1f };

        public static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        // Envelope of one target: zero outside its life, one on the plateau. A ramp target rises
        // linearly, so its offset grows at a constant rate. Every other edge is a smoothstep.
        public static float Weight(float secondsSinceOnset, SearchTarget target)
        {
            if (secondsSinceOnset <= 0f || secondsSinceOnset >= target.endSeconds - target.onsetSeconds)
                return 0f;
            if (secondsSinceOnset < target.riseSeconds)
                return target.rampSeconds > 0f ? secondsSinceOnset / target.riseSeconds
                    : Smooth(secondsSinceOnset / target.riseSeconds);
            float fromPlateauEnd = secondsSinceOnset - target.riseSeconds - target.holdSeconds;
            return fromPlateauEnd <= 0f ? 1f : 1f - Smooth(fromPlateauEnd / target.fallSeconds);
        }

        // Mean of the mosaic palette in linear light, so mean adaptation stays close to the Profiler.
        public static Vector3 MeanPaletteSrgb(Vector3[] palette)
        {
            Vector3 sum = Vector3.zero;
            foreach (Vector3 color in palette)
                sum += new Vector3(StudyProtocol.DecodeSrgb(color.x), StudyProtocol.DecodeSrgb(color.y),
                    StudyProtocol.DecodeSrgb(color.z));
            sum /= palette.Length;
            return new Vector3(StudyProtocol.EncodeSrgb(sum.x), StudyProtocol.EncodeSrgb(sum.y),
                StudyProtocol.EncodeSrgb(sum.z));
        }

        public static float[] DefaultRadii(SearchSettings settings)
        {
            var radii = new float[StudyProtocol.ReferenceColors().Count];
            for (int i = 0; i < radii.Length; i++)
                radii[i] = settings.DefaultRadius;
            return radii;
        }

        // Hue and chroma have no direction at a gray reference, as in the Profiler's OKLCH plan.
        public static bool SupportsColor(SearchSettings settings, Vector3 referenceSrgb) =>
            settings.axisSpace != AxisSpace.Oklch || settings.axisId == OklchProtocol.LightnessAxis
            || !OklchProtocol.IsNeutral(referenceSrgb);

        public static int[] SelectedColorIds(SearchSettings settings)
        {
            if (settings.colorIds != null && settings.colorIds.Length > 0)
                return (int[])settings.colorIds.Clone();
            List<Vector3> colors = StudyProtocol.ReferenceColors();
            var supported = new List<int>(colors.Count);
            for (int i = 0; i < colors.Count; i++)
                if (SupportsColor(settings, colors[i]))
                    supported.Add(i + 1);
            return supported.ToArray();
        }

        public static string AxisLabel(SearchPlan plan) => plan.axisSpace == AxisSpace.Oklch
            ? $"OKLCH {plan.axisName} (axis {plan.axisId})" : $"RGB axis {plan.axisId}";

        public static string AxisLabel(SearchSettings settings)
        {
            if (settings.axisSpace != AxisSpace.Oklch)
                return $"RGB axis {settings.axisId}";
            // Color 2 is chromatic, so it has a trial on every OKLCH axis.
            TrialSpec spec = StudyProtocol.MakeTrial(StudyProtocol.ReferenceColors()[1], 2, settings.axisId, AxisSpace.Oklch);
            return $"OKLCH {spec.axisName} (axis {settings.axisId})";
        }

        // The color of a disc at a signed multiple of the block's reference radius. This is the
        // Profiler's comparison color at t = multiple * radius for the same reference and axis.
        public static Vector3 DiscSrgb(SearchPlan plan, ColorBlock block, float multiple)
        {
            float t = multiple * block.radius;
            return plan.axisSpace == AxisSpace.Oklch
                ? OklchProtocol.ToSrgb(block.referenceOklch + t * block.oklchStep)
                : block.referenceSrgb + t * plan.unitAxis;
        }

        public static SearchPlan MakePlan(string participant, string mode, string runId, int runIndex,
            StudySettings study, SearchSettings settings, float[] radii, string radiiSource)
        {
            settings.Validate();
            List<Vector3> colors = StudyProtocol.ReferenceColors();
            int[] colorIds = SelectedColorIds(settings);
            if (radii == null || radii.Length != colors.Count)
                throw new ArgumentException("Reference radii must list one value per reference color.");
            foreach (int colorId in colorIds)
                if (!(radii[colorId - 1] > 0f))
                    throw new ArgumentException("Reference radii must be positive.");

            int seed = StableSeed(participant + "/search/" + runIndex);
            var random = new SearchRandom(seed);
            bool oklch = settings.axisSpace == AxisSpace.Oklch;
            // The axis is the same for every color. Its description comes from the Profiler's trial.
            TrialSpec axisSpec = StudyProtocol.MakeTrial(colors[colorIds[0] - 1], colorIds[0], settings.axisId,
                settings.axisSpace);
            var plan = new SearchPlan
            {
                participantId = participant, dataMode = mode, runId = runId, runIndex = runIndex,
                createdUtc = StudyProtocol.UtcNow(), applicationVersion = Application.version,
                viewingDistanceMetres = study.viewingDistanceMetres, axisSpace = settings.axisSpace,
                axisId = settings.axisId, axisName = oklch ? axisSpec.axisName : "", axis = axisSpec.axis,
                unitAxis = axisSpec.unitAxis,
                offsetModel = oklch
                    ? "sRGB of referenceOklch + m * R(c) * oklchStep, the Profiler's OKLCH trajectory"
                    : "c + m * R(c) * u in gamma-encoded sRGB",
                radiusUnits = oklch ? "local Oklab distance at the reference" : "gamma-encoded sRGB distance",
                paletteId = study.paletteId,
                targetProfile = settings.Ramp ? "ramp" : "step",
                backgroundKind = settings.background == SearchBackground.Mosaic ? "mosaic" : "uniform",
                backgroundSrgb = MeanPaletteSrgb(study.paletteSrgb),
                responseBindings = (string[])settings.responseBindings.Clone(), radiiSource = radiiSource,
                referenceRadii = (float[])radii.Clone(), settings = settings
            };
            plan.items = MakeItems(settings, random);
            plan.validationPointsDegrees = new Vector2[9];
            for (int row = 0; row < 3; row++)
                for (int column = 0; column < 3; column++)
                    plan.validationPointsDegrees[row * 3 + column] = new Vector2(
                        (column - 1) * settings.validationHalfWidthDegrees,
                        (1 - row) * settings.validationHalfHeightDegrees);

            int practiceCount = Mathf.Min(settings.practiceColorCount, colorIds.Length);
            // Ramp targets always end at the same multiple, in practice as in the main task.
            float[] practiceMultiples = settings.Ramp ? new[] { settings.rampMaxMultiple } : settings.practiceMultiples;
            float[] mainMultiples = settings.Ramp ? new[] { settings.rampMaxMultiple } : settings.colorMultiples;
            // Practice should be easy, so prefer colors that can show every practice multiple on both sides.
            var practiceIds = new List<int>();
            foreach (int colorId in colorIds)
            {
                TrialSpec spec = StudyProtocol.MakeTrial(colors[colorId - 1], colorId, settings.axisId, settings.axisSpace);
                bool fits = true;
                foreach (float multiple in practiceMultiples)
                    fits &= multiple * radii[colorId - 1] <= settings.gamutFraction * Mathf.Min(spec.tMax, -spec.tMin);
                if (fits)
                    practiceIds.Add(colorId);
            }
            if (practiceIds.Count < practiceCount)
                practiceIds = new List<int>(colorIds);
            random.Shuffle(practiceIds);
            practiceIds.RemoveRange(practiceCount, practiceIds.Count - practiceCount);
            plan.practice = MakePhase("practice", seed, settings.practiceSeconds, 0f, practiceIds.ToArray(),
                practiceMultiples, plan, colors, random);
            plan.main = MakePhase("main", seed, settings.mainSeconds, settings.pauseAtSeconds, colorIds,
                mainMultiples, plan, colors, random);
            return plan;
        }

        private static SearchItem[] MakeItems(SearchSettings settings, SearchRandom random)
        {
            int rows = settings.rowCounts.Length;
            float rowSpacing = settings.gridPitchDegrees * Mathf.Sqrt(3f) * .5f;
            int widest = 0;
            foreach (int count in settings.rowCounts)
                widest = Mathf.Max(widest, count);
            float halfWidth = Mathf.Max(.001f, (widest - 1) * settings.gridPitchDegrees * .5f);

            var items = new List<SearchItem>();
            for (int row = 0; row < rows; row++)
            {
                int count = settings.rowCounts[row];
                for (int column = 0; column < count; column++)
                {
                    float x = (column - (count - 1) * .5f) * settings.gridPitchDegrees
                        + random.Range(-settings.positionJitterDegrees, settings.positionJitterDegrees);
                    float y = ((rows - 1) * .5f - row) * rowSpacing
                        + random.Range(-settings.positionJitterDegrees, settings.positionJitterDegrees);
                    int regionColumn = x < -halfWidth / 3f ? 0 : x <= halfWidth / 3f ? 1 : 2;
                    int regionRow = y > 0f ? 0 : 1;
                    items.Add(new SearchItem
                    {
                        itemId = items.Count, xDegrees = x, yDegrees = y,
                        region = regionRow * RegionColumns + regionColumn,
                        backgroundMultiple = random.Range(-settings.backgroundMultipleRange,
                            settings.backgroundMultipleRange)
                    });
                }
            }
            return items.ToArray();
        }

        private static SearchPhasePlan MakePhase(string name, int seed, float duration, float pauseAt,
            int[] colorIds, float[] multiples, SearchPlan plan, List<Vector3> colors, SearchRandom random)
        {
            SearchSettings settings = plan.settings;
            var phase = new SearchPhasePlan
            {
                phase = name, seed = seed, durationSeconds = duration, multiples = (float[])multiples.Clone()
            };
            int[] order = OrderColors(colorIds, colors, settings.maxColorStepSrgb, random,
                out phase.worstColorStepSrgb);
            float blockSeconds = duration / order.Length;
            if (order.Length > 1 && blockSeconds < 3f * settings.colorTransitionSeconds)
                throw new ArgumentException("Too many colors for the phase duration.");

            // The planned break sits on the block boundary nearest the requested time. The base
            // color changes during the break, so the block before it has no transition.
            int pauseAfterBlock = -1;
            if (pauseAt > 0f && pauseAt < duration && order.Length > 1)
                pauseAfterBlock = Mathf.Clamp(Mathf.RoundToInt(pauseAt / blockSeconds) - 1, 0, order.Length - 2);
            phase.pauseAtSeconds = pauseAfterBlock < 0 ? 0f : (pauseAfterBlock + 1) * blockSeconds;

            phase.blocks = new ColorBlock[order.Length];
            for (int i = 0; i < order.Length; i++)
            {
                bool last = i == order.Length - 1 || i == pauseAfterBlock;
                float end = i == order.Length - 1 ? duration : (i + 1) * blockSeconds;
                TrialSpec spec = StudyProtocol.MakeTrial(colors[order[i] - 1], order[i], plan.axisId, plan.axisSpace);
                phase.blocks[i] = new ColorBlock
                {
                    blockId = i, colorId = order[i], referenceSrgb = spec.referenceSrgb,
                    referenceOklch = spec.referenceOklch, oklchStep = spec.oklchStep,
                    radius = plan.referenceRadii[order[i] - 1], tMin = spec.tMin, tMax = spec.tMax,
                    startSeconds = i * blockSeconds, endSeconds = end,
                    transitionStartSeconds = last ? end : end - settings.colorTransitionSeconds
                };
            }

            MakeTargets(phase, plan, random);
            return phase;
        }

        // Random walk through the colors with bounded steps, so the whole array never jumps far at once.
        private static int[] OrderColors(int[] ids, List<Vector3> colors, float maxStep, SearchRandom random,
            out float worstStep)
        {
            int[] best = null;
            worstStep = float.PositiveInfinity;
            for (int attempt = 0; attempt < ColorOrderAttempts; attempt++)
            {
                var remaining = new List<int>(ids);
                var order = new List<int>(ids.Length);
                int current = remaining[random.NextIndex(remaining.Count)];
                remaining.Remove(current);
                order.Add(current);
                float worst = 0f;
                var near = new List<int>();
                while (remaining.Count > 0)
                {
                    near.Clear();
                    int nearest = remaining[0];
                    foreach (int id in remaining)
                    {
                        float distance = Vector3.Distance(colors[id - 1], colors[current - 1]);
                        if (distance <= maxStep + .0001f)
                            near.Add(id);
                        if (distance < Vector3.Distance(colors[nearest - 1], colors[current - 1]))
                            nearest = id;
                    }
                    int next = near.Count > 0 ? near[random.NextIndex(near.Count)] : nearest;
                    worst = Mathf.Max(worst, Vector3.Distance(colors[next - 1], colors[current - 1]));
                    remaining.Remove(next);
                    order.Add(next);
                    current = next;
                }
                if (worst < worstStep)
                {
                    worstStep = worst;
                    best = order.ToArray();
                }
                if (worst <= maxStep + .0001f)
                    break;
            }
            return best;
        }

        private static void MakeTargets(SearchPhasePlan phase, SearchPlan plan, SearchRandom random)
        {
            SearchSettings settings = plan.settings;
            bool ramp = settings.Ramp;
            float life = settings.MaxTargetLifeSeconds;

            // No target is alive at the planned break, so the task stops and resumes on a clean array.
            var onsets = new List<float>();
            float segmentStart = 0f;
            for (int segment = 0; segment < 2; segment++)
            {
                float segmentEnd = segment == 0 && phase.pauseAtSeconds > 0f ? phase.pauseAtSeconds : phase.durationSeconds;
                float onset = segmentStart + random.Range(0f, .5f);
                while (onset + life <= segmentEnd)
                {
                    onsets.Add(onset);
                    onset += random.Range(settings.onsetGapMinSeconds, settings.onsetGapMaxSeconds);
                }
                if (segmentEnd >= phase.durationSeconds)
                    break;
                segmentStart = segmentEnd;
            }

            int count = onsets.Count;
            // Ramp: the duration of each ramp is fixed before its color, so that the block a target
            // belongs to is known. Consecutive targets use every duration once before one repeats.
            var rampOf = new float[count];
            if (ramp)
            {
                var durations = new List<float>();
                for (int i = 0; i < count; i++)
                {
                    if (durations.Count == 0)
                    {
                        durations.AddRange(settings.rampSeconds);
                        random.Shuffle(durations);
                    }
                    rampOf[i] = durations[durations.Count - 1];
                    durations.RemoveAt(durations.Count - 1);
                }
            }

            var isSize = new bool[count];
            var blockOf = new int[count];
            var colorTargetsLeft = new int[phase.blocks.Length];
            for (int i = 0; i < count; i++)
            {
                float middle = ramp ? onsets[i] + .5f * (rampOf[i] + settings.rampHoldSeconds)
                    : onsets[i] + settings.fadeInSeconds + .5f * settings.holdSeconds;
                blockOf[i] = BlockAt(phase, middle).blockId;
                colorTargetsLeft[blockOf[i]]++;
            }
            // Size targets are spread evenly through the sequence: one at a random place in each
            // stretch of 1 / fraction targets. Step: a color keeps one target per multiple where it
            // can, so the place is taken from colors that have targets to spare. Ramp: the place is
            // taken from the colors with the most targets left in that stretch.
            if (settings.sizeTargetFraction > 0f)
            {
                float stride = 1f / settings.sizeTargetFraction;
                var spare = new List<int>();
                for (float start = 0f; Mathf.RoundToInt(start + stride) <= count; start += stride)
                {
                    int first = Mathf.RoundToInt(start);
                    int end = Mathf.RoundToInt(start + stride);
                    spare.Clear();
                    int most = 0;
                    for (int i = first; i < end; i++)
                        most = Mathf.Max(most, colorTargetsLeft[blockOf[i]]);
                    for (int i = first; i < end; i++)
                        if (ramp ? colorTargetsLeft[blockOf[i]] == most : colorTargetsLeft[blockOf[i]] > phase.multiples.Length)
                            spare.Add(i);
                    int pick = spare.Count > 0 ? spare[random.NextIndex(spare.Count)] : first + random.NextIndex(end - first);
                    isSize[pick] = true;
                    colorTargetsLeft[blockOf[pick]]--;
                }
            }

            var decks = new Dictionary<int, List<float>>();
            var sizeDeck = new List<float>();
            var exclusions = new List<SearchExclusion>();
            var excluded = new HashSet<string>();
            var targets = new List<SearchTarget>(count);
            var regionCounts = new int[RegionColumns * RegionRows];
            var touched = new List<ColorBlock>();
            var candidates = new List<int>();

            for (int i = 0; i < count; i++)
            {
                float onset = onsets[i];
                float end = onset + (ramp ? settings.RampLifeSeconds(rampOf[i]) : life);
                ColorBlock nominal = phase.blocks[blockOf[i]];
                var target = new SearchTarget
                {
                    targetId = i + 1, onsetSeconds = onset, endSeconds = end,
                    blockId = nominal.blockId, colorId = nominal.colorId,
                    riseSeconds = ramp ? rampOf[i] : settings.fadeInSeconds,
                    holdSeconds = ramp ? settings.rampHoldSeconds : settings.holdSeconds,
                    fallSeconds = settings.fadeOutSeconds, rampSeconds = rampOf[i]
                };

                if (!isSize[i])
                {
                    TouchedBlocks(phase, onset, end, touched);
                    // Step: one deck of signed multiples per color. Ramp: one deck with the two
                    // sides per color and ramp duration, so the sides alternate within each duration.
                    int deckId = ramp ? nominal.colorId * 16 + Array.IndexOf(settings.rampSeconds, rampOf[i])
                        : nominal.colorId;
                    float[] cards = ramp ? RampSides : phase.multiples;
                    if (!decks.TryGetValue(deckId, out List<float> deck) || deck.Count == 0)
                        decks[deckId] = deck = NewDeck(cards, random);
                    // Deal from the deck. A combination that does not fit the gamut for this color
                    // (or for the neighbor it fades into) is noted and dropped. The same multiple on
                    // the other side then takes its place, so the color still shows that magnitude.
                    // A ramp stops at the gamut limit instead, and only a side whose limit lies below
                    // rampMinPeakMultiple is dropped. Of the two sides, the one that can rise further
                    // here goes first, so a neighbor with a tighter limit shortens as few ramps as possible.
                    if (ramp && deck.Count == 2 && Mathf.Abs(RampPeak(deck[1], touched, settings))
                        > Mathf.Abs(RampPeak(deck[0], touched, settings)))
                        deck.Reverse();
                    float chosen = 0f;
                    for (int attempt = 0; attempt < 2 && chosen == 0f; attempt++)
                    {
                        while (deck.Count > 0 && chosen == 0f)
                        {
                            float combo = deck[0];
                            deck.RemoveAt(0);
                            for (int side = 0; side < 2 && chosen == 0f; side++)
                            {
                                if (side == 1)
                                {
                                    combo = -combo;
                                    if (!deck.Remove(combo))
                                        break;
                                }
                                if (ramp)
                                    chosen = RampPeak(combo, touched, settings);
                                else if (Feasible(combo, touched, settings))
                                    chosen = combo;
                                if (chosen == 0f && excluded.Add(nominal.colorId + "/" + combo.ToString("R",
                                    System.Globalization.CultureInfo.InvariantCulture)))
                                    exclusions.Add(new SearchExclusion
                                    {
                                        colorId = nominal.colorId,
                                        signedMultiple = ramp ? combo * settings.rampMinPeakMultiple : combo,
                                        reason = ramp
                                            ? "the gamut fraction for this color or its neighbor lies below the smallest ramp peak"
                                            : "offset exceeds the gamut fraction for this color or its neighbor"
                                    });
                            }
                        }
                        if (chosen == 0f)
                            decks[deckId] = deck = NewDeck(cards, random);
                    }
                    if (chosen != 0f)
                    {
                        target.kind = ColorTarget;
                        target.signedMultiple = chosen;
                    }
                    else
                        isSize[i] = true;
                }
                if (isSize[i] && ramp)
                {
                    target.kind = SizeTarget;
                    target.sizeIncrement = settings.rampSizeIncrement;
                }
                else if (isSize[i])
                {
                    if (sizeDeck.Count == 0)
                    {
                        sizeDeck.AddRange(settings.sizeIncrements);
                        random.Shuffle(sizeDeck);
                    }
                    if (sizeDeck.Count == 0)
                        throw new ArgumentException("A size target is required but no size increments are set.");
                    target.kind = SizeTarget;
                    target.sizeIncrement = sizeDeck[sizeDeck.Count - 1];
                    sizeDeck.RemoveAt(sizeDeck.Count - 1);
                }

                // Position: away from targets still on screen and from discs that changed recently.
                float[] separations = { settings.minTargetSeparationDegrees, 1.01f * settings.gridPitchDegrees, 0f };
                for (int pass = 0; pass < separations.Length; pass++)
                {
                    candidates.Clear();
                    foreach (SearchItem item in plan.items)
                    {
                        bool allowed = true;
                        foreach (SearchTarget earlier in targets)
                        {
                            if (earlier.endSeconds + settings.itemReuseLockoutSeconds <= onset)
                                continue;
                            if (earlier.itemId == item.itemId)
                                allowed = false;
                            else if (earlier.endSeconds > onset && separations[pass] > 0f
                                && ItemDistance(plan.items[earlier.itemId], item) < separations[pass])
                                allowed = false;
                            if (!allowed)
                                break;
                        }
                        if (allowed)
                            candidates.Add(item.itemId);
                    }
                    if (candidates.Count > 0)
                    {
                        target.separationRelaxed = pass > 0;
                        break;
                    }
                }
                if (candidates.Count == 0)
                    throw new ArgumentException("No disc is free for a target. Use more discs or a longer onset gap.");

                int fewest = int.MaxValue;
                foreach (int candidate in candidates)
                    fewest = Mathf.Min(fewest, regionCounts[plan.items[candidate].region]);
                candidates.RemoveAll(candidate => regionCounts[plan.items[candidate].region] != fewest);
                target.itemId = candidates[random.NextIndex(candidates.Count)];
                regionCounts[plan.items[target.itemId].region]++;
                if (ramp && target.kind == ColorTarget)
                {
                    // Every ramp of one duration changes at the same rate, rampMaxMultiple per
                    // rampSeconds, starting from the disc's own offset. The life of the target is
                    // fixed, so a ramp that reaches its peak sooner holds it for longer.
                    target.riseSeconds = rampOf[i] / settings.rampMaxMultiple
                        * Mathf.Abs(target.signedMultiple - plan.items[target.itemId].backgroundMultiple);
                    target.holdSeconds = rampOf[i] + settings.rampHoldSeconds - target.riseSeconds;
                }
                targets.Add(target);
            }

            phase.targets = targets.ToArray();
            phase.exclusions = exclusions.ToArray();
        }

        // Every multiple once with each sign. The first half holds every multiple once, so a color
        // with at least as many color targets as multiples shows every magnitude. The second half
        // repeats them on the other side in a new order. Signs alternate so that any run of
        // consecutive draws is balanced to within one.
        private static List<float> NewDeck(float[] multiples, SearchRandom random)
        {
            var order = new List<float>(multiples);
            random.Shuffle(order);
            float sign = random.NextIndex(2) == 0 ? 1f : -1f;
            var deck = new List<float>(2 * multiples.Length);
            var even = new List<float>();
            var odd = new List<float>();
            for (int i = 0; i < order.Count; i++)
            {
                float value = (i % 2 == 0 ? sign : -sign) * order[i];
                deck.Add(value);
                (i % 2 == 0 ? even : odd).Add(-value);
            }
            random.Shuffle(even);
            random.Shuffle(odd);
            for (int i = 0; i < even.Count; i++)
            {
                deck.Add(even[i]);
                if (i < odd.Count)
                    deck.Add(odd[i]);
            }
            return deck;
        }

        public static ColorBlock BlockAt(SearchPhasePlan phase, float seconds)
        {
            foreach (ColorBlock block in phase.blocks)
                if (seconds < block.endSeconds)
                    return block;
            return phase.blocks[phase.blocks.Length - 1];
        }

        // Every block whose color can contribute to the base color while a target is alive.
        private static void TouchedBlocks(SearchPhasePlan phase, float onset, float end, List<ColorBlock> touched)
        {
            touched.Clear();
            foreach (ColorBlock block in phase.blocks)
            {
                if (block.startSeconds >= end || block.endSeconds <= onset)
                    continue;
                touched.Add(block);
            }
            ColorBlock lastTouched = touched[touched.Count - 1];
            if (end > lastTouched.transitionStartSeconds && lastTouched.blockId + 1 < phase.blocks.Length)
                touched.Add(phase.blocks[lastTouched.blockId + 1]);
        }

        private static bool Feasible(float signedMultiple, List<ColorBlock> blocks, SearchSettings settings)
        {
            foreach (ColorBlock block in blocks)
            {
                float limit = signedMultiple > 0f ? block.tMax : -block.tMin;
                if (Mathf.Abs(signedMultiple) * block.radius > settings.gamutFraction * limit)
                    return false;
            }
            return true;
        }

        // Signed peak of a ramp on one side: rampMaxMultiple, or the gamut limit of the touched blocks
        // if that is smaller, rounded down to a thousandth. Zero when the side cannot reach rampMinPeakMultiple.
        private static float RampPeak(float side, List<ColorBlock> blocks, SearchSettings settings)
        {
            float peak = settings.rampMaxMultiple;
            foreach (ColorBlock block in blocks)
            {
                float limit = settings.gamutFraction * (side > 0f ? block.tMax : -block.tMin) / block.radius;
                if (limit < peak)
                    peak = Mathf.Floor(limit * 1000f) / 1000f;
            }
            return peak >= settings.rampMinPeakMultiple ? (side > 0f ? peak : -peak) : 0f;
        }

        public static float ItemDistance(SearchItem a, SearchItem b)
        {
            float dx = a.xDegrees - b.xDegrees;
            float dy = a.yDegrees - b.yDegrees;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // Returns an empty list when the plan satisfies every structural requirement.
        public static List<string> Verify(SearchPlan plan)
        {
            var failures = new List<string>();
            SearchSettings settings = plan.settings;
            float halfDisc = .5f * settings.MaxDiscDiameterDegrees + settings.outlineArcminutes / 60f;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < plan.items.Length; i++)
            {
                SearchItem item = plan.items[i];
                if (item.itemId != i)
                    failures.Add("Item IDs must match their positions in the list.");
                if (Mathf.Abs(item.xDegrees) + halfDisc > .5f * settings.panelWidthDegrees
                    || Mathf.Abs(item.yDegrees) + halfDisc > .5f * settings.panelHeightDegrees)
                    failures.Add($"Item {i} does not fit on the panel.");
                if (Mathf.Abs(item.backgroundMultiple) > settings.backgroundMultipleRange + 1e-6f)
                    failures.Add($"Item {i} exceeds the background multiple range.");
                for (int j = 0; j < i; j++)
                    closest = Mathf.Min(closest, ItemDistance(item, plan.items[j]));
            }
            if (plan.items.Length > 1 && closest < 2f * halfDisc + .5f)
                failures.Add($"Discs come within {closest:F2} degrees of each other.");
            foreach (Vector2 point in plan.validationPointsDegrees)
                if (Mathf.Abs(point.x) > .5f * settings.panelWidthDegrees
                    || Mathf.Abs(point.y) > .5f * settings.panelHeightDegrees)
                    failures.Add("A validation point lies outside the panel.");

            VerifyPhase(plan, plan.practice, failures);
            VerifyPhase(plan, plan.main, failures);
            return failures;
        }

        private static void VerifyPhase(SearchPlan plan, SearchPhasePlan phase, List<string> failures)
        {
            SearchSettings settings = plan.settings;
            string name = phase.phase;
            bool ramp = settings.Ramp;
            float life = settings.MaxTargetLifeSeconds;

            for (int i = 0; i < phase.blocks.Length; i++)
            {
                ColorBlock block = phase.blocks[i];
                float expectedStart = i == 0 ? 0f : phase.blocks[i - 1].endSeconds;
                if (block.blockId != i || Mathf.Abs(block.startSeconds - expectedStart) > 1e-3f
                    || block.transitionStartSeconds <= block.startSeconds
                    || block.transitionStartSeconds > block.endSeconds)
                    failures.Add($"{name}: block {i} has inconsistent times.");
                if (phase.pauseAtSeconds > 0f && phase.pauseAtSeconds > block.startSeconds + 1e-3f
                    && phase.pauseAtSeconds < block.endSeconds - 1e-3f)
                    failures.Add($"{name}: the planned break is not on a block boundary.");
                if (phase.pauseAtSeconds > 0f && Mathf.Abs(phase.pauseAtSeconds - block.endSeconds) <= 1e-3f
                    && block.transitionStartSeconds < block.endSeconds)
                    failures.Add($"{name}: a color transition runs into the planned break.");
                float background = settings.backgroundMultipleRange * block.radius;
                if (background > block.tMax || background > -block.tMin)
                    failures.Add($"{name}: background offsets leave the gamut at color {block.colorId}.");
            }
            if (Mathf.Abs(phase.blocks[phase.blocks.Length - 1].endSeconds - phase.durationSeconds) > 1e-3f)
                failures.Add($"{name}: blocks do not cover the phase.");

            var perColor = new Dictionary<int, int[]>();
            var magnitudes = new Dictionary<int, HashSet<float>>();
            // Ramp: sides per color and ramp duration, and how often each duration is used.
            var perRamp = new Dictionary<int, int[]>();
            var rampUses = new int[settings.rampSeconds.Length];
            var regionCounts = new int[RegionColumns * RegionRows];
            for (int i = 0; i < phase.targets.Length; i++)
            {
                SearchTarget target = phase.targets[i];
                if (target.targetId != i + 1 || (i > 0 && target.onsetSeconds < phase.targets[i - 1].onsetSeconds))
                    failures.Add($"{name}: targets are not in onset order.");
                float targetLife = target.endSeconds - target.onsetSeconds;
                if (target.onsetSeconds < 0f || target.endSeconds > phase.durationSeconds + 1e-3f)
                    failures.Add($"{name}: target {target.targetId} does not fit in the phase.");
                if (target.riseSeconds <= 0f || target.holdSeconds < 0f || target.fallSeconds <= 0f
                    || Mathf.Abs(target.riseSeconds + target.holdSeconds + target.fallSeconds - targetLife) > 1e-3f)
                    failures.Add($"{name}: target {target.targetId} has an inconsistent time course.");
                int rampIndex = Array.IndexOf(settings.rampSeconds, target.rampSeconds);
                if (ramp ? rampIndex < 0 || Mathf.Abs(targetLife - settings.RampLifeSeconds(target.rampSeconds)) > 1e-3f
                    : target.rampSeconds != 0f || Mathf.Abs(targetLife - life) > 1e-3f
                        || target.riseSeconds != settings.fadeInSeconds || target.holdSeconds != settings.holdSeconds)
                    failures.Add($"{name}: target {target.targetId} does not follow the {plan.targetProfile} time course.");
                else if (ramp)
                    rampUses[rampIndex]++;
                if (phase.pauseAtSeconds > 0f && target.onsetSeconds < phase.pauseAtSeconds
                    && target.endSeconds > phase.pauseAtSeconds + 1e-3f)
                    failures.Add($"{name}: target {target.targetId} is alive at the planned break.");
                bool color = target.kind == ColorTarget;
                if (!color && target.kind != SizeTarget)
                    failures.Add($"{name}: target {target.targetId} has an unknown kind.");
                if (color != (target.signedMultiple != 0f) || color == (target.sizeIncrement != 0f))
                    failures.Add($"{name}: target {target.targetId} mixes color and size changes.");
                regionCounts[plan.items[target.itemId].region]++;
                if (ramp && rampIndex >= 0)
                {
                    // A ramp ends at rampMaxMultiple, or lower at a gamut limit, and always rises at the same rate.
                    float peak = Mathf.Abs(target.signedMultiple);
                    float travel = Mathf.Abs(target.signedMultiple - plan.items[target.itemId].backgroundMultiple);
                    if (color && (peak > settings.rampMaxMultiple + 1e-6f || peak < settings.rampMinPeakMultiple - 1e-6f
                        || Mathf.Abs(target.riseSeconds * settings.rampMaxMultiple - target.rampSeconds * travel) > 1e-3f))
                        failures.Add($"{name}: target {target.targetId} has a wrong ramp peak or rate.");
                    if (!color && (target.sizeIncrement != settings.rampSizeIncrement
                        || target.riseSeconds != target.rampSeconds))
                        failures.Add($"{name}: target {target.targetId} has a wrong size ramp.");
                    if (color)
                    {
                        int rampKey = target.colorId * 16 + rampIndex;
                        if (!perRamp.TryGetValue(rampKey, out int[] sides))
                            perRamp[rampKey] = sides = new int[2];
                        sides[target.signedMultiple > 0f ? 0 : 1]++;
                    }
                }
                if (color)
                {
                    if (!perColor.TryGetValue(target.colorId, out int[] signs))
                        perColor[target.colorId] = signs = new int[2];
                    signs[target.signedMultiple > 0f ? 0 : 1]++;
                    if (!magnitudes.TryGetValue(target.colorId, out HashSet<float> seen))
                        magnitudes[target.colorId] = seen = new HashSet<float>();
                    seen.Add(Mathf.Abs(target.signedMultiple));
                }

                for (int j = 0; j < i; j++)
                {
                    SearchTarget earlier = phase.targets[j];
                    if (earlier.endSeconds + settings.itemReuseLockoutSeconds > target.onsetSeconds
                        && earlier.itemId == target.itemId)
                        failures.Add($"{name}: target {target.targetId} reuses a disc too soon.");
                    if (earlier.endSeconds > target.onsetSeconds && !target.separationRelaxed
                        && ItemDistance(plan.items[earlier.itemId], plan.items[target.itemId])
                        < settings.minTargetSeparationDegrees)
                        failures.Add($"{name}: target {target.targetId} is too close to another target.");
                }
            }

            var limited = new HashSet<int>();
            foreach (SearchExclusion exclusion in phase.exclusions)
                limited.Add(exclusion.colorId);
            foreach (KeyValuePair<int, int[]> entry in perColor)
            {
                if (limited.Contains(entry.Key) || ramp)
                    continue;
                if (Mathf.Abs(entry.Value[0] - entry.Value[1]) > 1)
                    failures.Add($"{name}: color {entry.Key} has unbalanced signs "
                        + $"({entry.Value[0]} positive, {entry.Value[1]} negative).");
                // A color shows as many different multiples as its number of color targets allows.
                if (magnitudes[entry.Key].Count < Mathf.Min(phase.multiples.Length, entry.Value[0] + entry.Value[1]))
                    failures.Add($"{name}: color {entry.Key} repeats a multiple before showing every multiple.");
            }
            // Ramp: within a color the two sides alternate for each ramp duration.
            foreach (KeyValuePair<int, int[]> entry in perRamp)
                if (!limited.Contains(entry.Key / 16) && Mathf.Abs(entry.Value[0] - entry.Value[1]) > 1)
                    failures.Add($"{name}: color {entry.Key / 16} has unbalanced signs for one ramp duration "
                        + $"({entry.Value[0]} positive, {entry.Value[1]} negative).");
            if (ramp)
            {
                int fewest = int.MaxValue, most = 0;
                foreach (int uses in rampUses)
                {
                    fewest = Mathf.Min(fewest, uses);
                    most = Mathf.Max(most, uses);
                }
                if (most - fewest > 1)
                    failures.Add($"{name}: ramp durations are used unequally ({fewest} to {most} targets).");
            }
            if (phase.phase == "main")
                foreach (ColorBlock block in phase.blocks)
                    if (!perColor.TryGetValue(block.colorId, out int[] signs) || signs[0] + signs[1] < 3)
                        failures.Add($"{name}: color {block.colorId} has fewer than three color targets.");
            if (phase.phase == "main")
            {
                int low = int.MaxValue, high = 0;
                foreach (int value in regionCounts)
                {
                    low = Mathf.Min(low, value);
                    high = Mathf.Max(high, value);
                }
                if (high - low > 1 + phase.targets.Length / 20)
                    failures.Add($"{name}: targets are unevenly spread over regions ({low} to {high}).");
            }

            // Sample the realized stimulus: every color in gamut, concurrency within bounds.
            var evaluator = new SearchEvaluator(plan, phase);
            var srgb = new Vector3[plan.items.Length];
            var diameters = new float[plan.items.Length];
            int expectedLow = Mathf.FloorToInt(settings.MinTargetLifeSeconds / settings.onsetGapMaxSeconds);
            int expectedHigh = Mathf.FloorToInt(life / settings.onsetGapMinSeconds) + 1;
            for (float t = 0f; t < phase.durationSeconds; t += .1f)
            {
                evaluator.Evaluate(t, srgb, diameters);
                if (evaluator.ClampedChannels > 0)
                {
                    failures.Add($"{name}: a color leaves the gamut at {t:F1} s.");
                    break;
                }
                bool steady = t > life + 1f && t < phase.durationSeconds - life - 1f
                    && (phase.pauseAtSeconds <= 0f || t < phase.pauseAtSeconds - life - 1f
                        || t > phase.pauseAtSeconds + life + 1f);
                if (steady && (evaluator.ActiveTargets.Count < expectedLow || evaluator.ActiveTargets.Count > expectedHigh))
                {
                    failures.Add($"{name}: {evaluator.ActiveTargets.Count} targets on screen at {t:F1} s.");
                    break;
                }
            }

            // On its plateau a color target sits at c + m * r * u exactly. On an OKLCH axis the
            // displayed color, converted back independently, is m * r from the reference along the axis.
            foreach (SearchTarget target in phase.targets)
            {
                if (target.kind != ColorTarget)
                    continue;
                float t = target.onsetSeconds + target.riseSeconds + .5f * target.holdSeconds;
                evaluator.Evaluate(t, srgb, diameters);
                bool hit;
                if (plan.axisSpace == AxisSpace.Rgb)
                    hit = (srgb[target.itemId] - (evaluator.BaseSrgb
                        + target.signedMultiple * evaluator.Radius * plan.unitAxis)).magnitude <= 1e-5f;
                else if (evaluator.TransitionWeight > 0f)
                    continue;
                else
                {
                    ColorBlock block = phase.blocks[evaluator.BlockIndex];
                    hit = OklchOffsetError(block.referenceSrgb, srgb[target.itemId],
                        target.signedMultiple * block.radius * plan.unitAxis) <= 2e-5;
                }
                if (!hit)
                {
                    failures.Add($"{name}: target {target.targetId} misses its plateau color.");
                    break;
                }
            }
        }

        // Largest deviation between the measured offset of a displayed color from its reference, in
        // local (hue tangent, chroma, lightness) coordinates, and the expected offset.
        private static double OklchOffsetError(Vector3 referenceSrgb, Vector3 displayedSrgb, Vector3 expected)
        {
            SrgbToOklab(referenceSrgb, out double l0, out double a0, out double b0);
            SrgbToOklab(displayedSrgb, out double l1, out double a1, out double b1);
            double chroma0 = Math.Sqrt(a0 * a0 + b0 * b0);
            double chroma1 = Math.Sqrt(a1 * a1 + b1 * b1);
            // Signed hue angle from the reference to the displayed color. Zero at a gray reference.
            double hue = chroma0 > 0.0 ? Math.Atan2(a0 * b1 - b0 * a1, a0 * a1 + b0 * b1) : 0.0;
            return Math.Max(Math.Abs(chroma0 * hue - expected.x),
                Math.Max(Math.Abs(chroma1 - chroma0 - expected.y), Math.Abs(l1 - l0 - expected.z)));
        }

        private static void SrgbToOklab(Vector3 srgb, out double lightness, out double a, out double b)
        {
            double red = DecodeSrgbExact(srgb.x), green = DecodeSrgbExact(srgb.y), blue = DecodeSrgbExact(srgb.z);
            double l = Math.Pow(.4122214708 * red + .5363325363 * green + .0514459929 * blue, 1.0 / 3.0);
            double m = Math.Pow(.2119034982 * red + .6806995451 * green + .1073969566 * blue, 1.0 / 3.0);
            double s = Math.Pow(.0883024619 * red + .2817188376 * green + .6299787005 * blue, 1.0 / 3.0);
            lightness = .2104542553 * l + .7936177850 * m - .0040720468 * s;
            a = 1.9779984951 * l - 2.4285922050 * m + .4505937099 * s;
            b = .0259040371 * l + .7827717662 * m - .8086757660 * s;
        }

        private static double DecodeSrgbExact(double channel) => channel <= .04045
            ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);

        public static string Summary(SearchPlan plan)
        {
            SearchPhasePlan main = plan.main;
            SearchSettings settings = plan.settings;
            int colorTargets = 0, relaxed = 0, shortened = 0;
            foreach (SearchTarget target in main.targets)
            {
                if (target.kind == ColorTarget)
                    colorTargets++;
                if (target.kind == ColorTarget && settings.Ramp
                    && Mathf.Abs(target.signedMultiple) < settings.rampMaxMultiple)
                    shortened++;
                if (target.separationRelaxed)
                    relaxed++;
            }
            string profile = settings.Ramp
                ? $"ramp targets to {settings.rampMaxMultiple.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} "
                    + $"({shortened} stop at a gamut limit)"
                : "step targets";
            return $"{plan.items.Length} discs, {AxisLabel(plan)}, {main.blocks.Length} colors, {profile}, "
                + $"{main.targets.Length} targets ({colorTargets} color, {main.targets.Length - colorTargets} size), "
                + $"{main.exclusions.Length} excluded combinations, {relaxed} relaxed separations, "
                + $"largest color step {main.worstColorStepSrgb:F2}, break at {main.pauseAtSeconds:F1} s";
        }

        public static int StableSeed(string text)
        {
            unchecked
            {
                uint hash = 2166136261u;
                foreach (char value in text)
                    hash = (hash ^ value) * 16777619u;
                return (int)(hash == 0 ? 1u : hash);
            }
        }
    }

    // The realized stimulus at one moment of the task clock.
    public sealed class SearchEvaluator
    {
        private readonly SearchPlan plan;
        private readonly SearchPhasePlan phase;
        private readonly float[] multiples;

        public readonly List<int> ActiveTargets = new List<int>();
        public readonly List<float> ActiveWeights = new List<float>();
        // What each target on screen shows in this frame: the signed multiple of its disc (color
        // targets) or the fractional diameter increase (size targets).
        public readonly List<float> ActiveLevels = new List<float>();
        public int BlockIndex { get; private set; }
        public float TransitionWeight { get; private set; }
        public Vector3 BaseSrgb { get; private set; }
        public float Radius { get; private set; }
        public int ClampedChannels { get; private set; }

        public SearchEvaluator(SearchPlan plan, SearchPhasePlan phase)
        {
            this.plan = plan;
            this.phase = phase;
            multiples = new float[plan.items.Length];
        }

        public void Evaluate(float seconds, Vector3[] itemSrgb, float[] itemDiameterDegrees)
        {
            SearchSettings settings = plan.settings;
            ColorBlock block = SearchProtocol.BlockAt(phase, seconds);
            ColorBlock next = null;
            BlockIndex = block.blockId;
            TransitionWeight = 0f;
            BaseSrgb = block.referenceSrgb;
            Radius = block.radius;
            if (seconds > block.transitionStartSeconds && block.blockId + 1 < phase.blocks.Length)
            {
                next = phase.blocks[block.blockId + 1];
                TransitionWeight = SearchProtocol.Smooth((seconds - block.transitionStartSeconds)
                    / (block.endSeconds - block.transitionStartSeconds));
                BaseSrgb = Vector3.Lerp(block.referenceSrgb, next.referenceSrgb, TransitionWeight);
                Radius = Mathf.Lerp(block.radius, next.radius, TransitionWeight);
            }

            for (int i = 0; i < multiples.Length; i++)
            {
                multiples[i] = plan.items[i].backgroundMultiple;
                itemDiameterDegrees[i] = settings.discDiameterDegrees;
            }

            ActiveTargets.Clear();
            ActiveWeights.Clear();
            ActiveLevels.Clear();
            foreach (SearchTarget target in phase.targets)
            {
                if (target.onsetSeconds >= seconds)
                    break;
                if (target.endSeconds <= seconds)
                    continue;
                float weight = SearchProtocol.Weight(seconds - target.onsetSeconds, target);
                ActiveTargets.Add(target.targetId);
                ActiveWeights.Add(weight);
                if (target.kind == SearchProtocol.ColorTarget)
                {
                    multiples[target.itemId] = Mathf.Lerp(multiples[target.itemId], target.signedMultiple, weight);
                    ActiveLevels.Add(multiples[target.itemId]);
                }
                else
                {
                    itemDiameterDegrees[target.itemId] = settings.discDiameterDegrees
                        * (1f + target.sizeIncrement * weight);
                    ActiveLevels.Add(target.sizeIncrement * weight);
                }
            }

            // Between two base colors every disc blends, in sRGB, from its color in this block to its
            // color in the next one at the same multiple. On an RGB axis this equals
            // BaseSrgb + multiple * Radius * unitAxis.
            int clamped = 0;
            for (int i = 0; i < multiples.Length; i++)
            {
                Vector3 color = SearchProtocol.DiscSrgb(plan, block, multiples[i]);
                if (next != null)
                    color = Vector3.Lerp(color, SearchProtocol.DiscSrgb(plan, next, multiples[i]), TransitionWeight);
                for (int channel = 0; channel < 3; channel++)
                    if (color[channel] < 0f || color[channel] > 1f)
                    {
                        color[channel] = Mathf.Clamp01(color[channel]);
                        clamped++;
                    }
                itemSrgb[i] = color;
            }
            ClampedChannels = clamped;
        }
    }

    // xorshift32 with rejection sampling, so plans are identical on every platform.
    public sealed class SearchRandom
    {
        private uint state;

        public SearchRandom(int seed) => state = seed == 0 ? 1u : unchecked((uint)seed);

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

        // Uniform in [0, 1) with 24 bits, exactly representable as a float.
        public float NextFloat() => (Next() >> 8) / 16777216f;

        public float Range(float low, float high) => low + (high - low) * NextFloat();

        public void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = NextIndex(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
