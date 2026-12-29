using System;
using System.Collections.Generic;
using System.Linq;
using ColorGrain.Search;
using UnityEditor;
using UnityEngine;

namespace ColorGrain.Editor
{
    public static class VerifySearch
    {
        [MenuItem("Tools/Color Grain/Verify Search Protocol")]
        public static void Run()
        {
            var study = new StudySettings();
            study.Validate();
            int plans = 0;
            SearchPlan first = null;
            var defaults = new SearchSettings();
            Check(defaults.axisSpace == AxisSpace.Oklch && defaults.axisId == 1
                && SearchProtocol.AxisLabel(defaults) == "OKLCH Hue (axis 1)", "The task defaults to the OKLCH Hue axis");
            Check(defaults.Ramp, "The task defaults to ramp targets");
            SearchPlan firstStep = null;
            var axes = new[]
            {
                (AxisSpace.Oklch, 1, 30), (AxisSpace.Oklch, 2, 30), (AxisSpace.Oklch, 3, 35), (AxisSpace.Oklch, 5, 30),
                (AxisSpace.Rgb, 7, 35), (AxisSpace.Rgb, 4, 35), (AxisSpace.Rgb, 1, 35)
            };
            foreach ((AxisSpace space, int axisId, int colorCount) in axes)
                foreach (string participant in new[] { "VERIFY", "P001", "P002", "P003" })
                    for (int run = 1; run <= 4; run++)
                    {
                        // Runs 1 and 2 use ramp targets, runs 3 and 4 the same seeds with step targets.
                        bool stepProfile = run > 2;
                        var settings = new SearchSettings
                        {
                            axisSpace = space, axisId = axisId,
                            targetProfile = stepProfile ? TargetProfile.Step : TargetProfile.Ramp
                        };
                        SearchPlan plan = SearchProtocol.MakePlan(participant, "debug", "verify", stepProfile ? run - 2 : run,
                            study, settings, SearchProtocol.DefaultRadii(settings), "default");
                        List<string> problems = SearchProtocol.Verify(plan);
                        Check(problems.Count == 0, problems.Count > 0 ? problems[0] : "");
                        Check(plan.items.Length == settings.rowCounts.Sum(), "One disc per grid position");
                        // Gray references have no hue or chroma direction, as in the Profiler's OKLCH plan.
                        Check(plan.main.blocks.Length == colorCount
                            && plan.main.blocks.Select(block => block.colorId).Distinct().Count() == colorCount,
                            "Every reference color the axis supports has one block");
                        Check(plan.axisSpace == space && plan.axisId == axisId
                            && plan.targetProfile == (stepProfile ? "step" : "ramp"), "The plan records its axis and time course");
                        // A target on its plateau shows the Profiler's comparison color at t = m * R.
                        var evaluator = new SearchEvaluator(plan, plan.main);
                        var srgb = new Vector3[plan.items.Length];
                        var diameters = new float[plan.items.Length];
                        foreach (SearchTarget target in plan.main.targets.Where(t => t.kind == SearchProtocol.ColorTarget).Take(40))
                        {
                            // A ramp of one duration changes at the same rate wherever it stops.
                            if (!stepProfile)
                            {
                                float background = plan.items[target.itemId].backgroundMultiple;
                                evaluator.Evaluate(target.onsetSeconds + .25f * target.riseSeconds, srgb, diameters);
                                float level = evaluator.ActiveLevels[evaluator.ActiveTargets.IndexOf(target.targetId)];
                                Check(Mathf.Abs(level - Mathf.Lerp(background, target.signedMultiple, .25f)) < 1e-3f
                                    && Mathf.Abs(target.riseSeconds * settings.rampMaxMultiple
                                        - target.rampSeconds * Mathf.Abs(target.signedMultiple - background)) < 1e-3f
                                    && Mathf.Abs(target.riseSeconds + target.holdSeconds
                                        - target.rampSeconds - settings.rampHoldSeconds) < 1e-3f,
                                    "A ramp target rises linearly at the rate of its duration");
                            }
                            evaluator.Evaluate(target.onsetSeconds + target.riseSeconds + .5f * target.holdSeconds,
                                srgb, diameters);
                            if (evaluator.TransitionWeight > 0f)
                                continue;
                            ColorBlock block = plan.main.blocks[evaluator.BlockIndex];
                            TrialSpec trial = StudyProtocol.MakeTrial(block.referenceSrgb, block.colorId, axisId, space);
                            Check((trial.ComparisonAt(target.signedMultiple * block.radius) - srgb[target.itemId]).magnitude < 1e-6f,
                                "A plateau color equals the Profiler's comparison color");
                        }
                        // The envelope has no jumps at 120 Hz and the plateau is exact.
                        foreach (SearchTarget target in plan.main.targets.Take(12))
                        {
                            float previous = 0f;
                            for (float t = 0f; t <= target.endSeconds - target.onsetSeconds; t += 1f / 120f)
                            {
                                float weight = SearchProtocol.Weight(t, target);
                                Check(Mathf.Abs(weight - previous) < .02f, "The target envelope is continuous");
                                previous = weight;
                            }
                            Check(SearchProtocol.Weight(target.riseSeconds + .5f * target.holdSeconds, target) == 1f,
                                "The plateau is at full strength");
                        }
                        if (stepProfile)
                            firstStep ??= plan;
                        else
                            first ??= plan;
                        plans++;
                    }

            // On the default hue axis some colors sit close to the gamut limit. A ramp stops there, a
            // side that cannot reach the smallest peak is left out, and step offsets beyond it are dropped.
            Check(first.axisSpace == AxisSpace.Oklch && first.main.exclusions.Length > 0
                && firstStep.main.exclusions.Length > 0, "Hue offsets beyond the gamut limit are excluded and recorded");
            Check(first.main.targets.Any(target => target.kind == SearchProtocol.ColorTarget
                    && Mathf.Abs(target.signedMultiple) < .9f * defaults.rampMaxMultiple
                    && target.riseSeconds < target.rampSeconds && target.holdSeconds > defaults.rampHoldSeconds)
                && first.main.targets.All(target => target.kind != SearchProtocol.ColorTarget
                    || Mathf.Abs(target.signedMultiple) >= defaults.rampMinPeakMultiple),
                "A ramp near the gamut limit stops early and holds for longer");
            Check(first.main.targets.All(target => defaults.rampSeconds.Contains(target.rampSeconds))
                && defaults.rampSeconds.All(seconds => first.main.targets.Any(target => target.rampSeconds == seconds)),
                "Ramp targets use every ramp duration");
            Check(firstStep.main.targets.All(target => target.rampSeconds == 0f
                    && target.riseSeconds == defaults.fadeInSeconds && target.holdSeconds == defaults.holdSeconds),
                "Step targets keep the fade and hold times");

            // The two time courses do not share settings: each leaves the other's schedule alone.
            var otherStep = new SearchSettings
            {
                targetProfile = TargetProfile.Step, rampSeconds = new[] { 3f, 6f, 9f }, rampMaxMultiple = 3f,
                rampHoldSeconds = 1f, rampMinPeakMultiple = 1f, rampSizeIncrement = .2f
            };
            SearchPlan otherStepPlan = SearchProtocol.MakePlan(firstStep.participantId, "debug", "verify", firstStep.runIndex,
                study, otherStep, SearchProtocol.DefaultRadii(otherStep), "default");
            Check(Signature(firstStep) == Signature(otherStepPlan), "Ramp settings leave a step schedule alone");
            var otherRamp = new SearchSettings
            {
                colorMultiples = new[] { .5f, 1f }, sizeIncrements = new[] { .08f }, fadeInSeconds = 2f, holdSeconds = 4f,
                practiceMultiples = new[] { 2f }
            };
            SearchPlan otherRampPlan = SearchProtocol.MakePlan(first.participantId, "debug", "verify", first.runIndex,
                study, otherRamp, SearchProtocol.DefaultRadii(otherRamp), "default");
            Check(Signature(first) == Signature(otherRampPlan), "Step settings leave a ramp schedule alone");
            bool rejectedRamp = false;
            try
            {
                new SearchSettings { rampSeconds = new[] { 4f, 4f } }.Validate();
            }
            catch (ArgumentException)
            {
                rejectedRamp = true;
            }
            Check(rejectedRamp, "A repeated ramp duration is rejected");
            bool rejectedGray = false;
            try
            {
                new SearchSettings { colorIds = new[] { 14 } }.Validate();
            }
            catch (ArgumentException)
            {
                rejectedGray = true;
            }
            Check(rejectedGray, "A gray reference is rejected on the hue axis");

            // The schedule is a pure function of participant, run index and settings.
            var repeatSettings = new SearchSettings { axisSpace = first.axisSpace, axisId = first.axisId };
            SearchPlan repeat = SearchProtocol.MakePlan(first.participantId, "debug", "verify", first.runIndex, study,
                repeatSettings, SearchProtocol.DefaultRadii(repeatSettings), "default");
            Check(Signature(first) == Signature(repeat), "The same seed reproduces the schedule");
            SearchPlan retest = SearchProtocol.MakePlan(first.participantId, "debug", "verify", first.runIndex + 1, study,
                repeatSettings, SearchProtocol.DefaultRadii(repeatSettings), "default");
            Check(Signature(first) != Signature(retest), "A retest run gets a different schedule");

            // The background and the found-it response never change the schedule.
            var patterned = new SearchSettings
            {
                axisSpace = first.axisSpace, axisId = first.axisId, background = SearchBackground.Mosaic,
                responseBindings = new string[0]
            };
            SearchPlan mosaicPlan = SearchProtocol.MakePlan(first.participantId, "debug", "verify", first.runIndex, study,
                patterned, SearchProtocol.DefaultRadii(patterned), "default");
            Check(Signature(first) == Signature(mosaicPlan), "The background and response settings leave the schedule alone");
            Check(first.backgroundKind == "uniform" && mosaicPlan.backgroundKind == "mosaic"
                && first.responseBindings.Length == 2 && mosaicPlan.responseBindings.Length == 0,
                "The plan records its background and response bindings");

            // The mosaic is deterministic and its mean stays close to the uniform background.
            SearchMosaic.Image mosaic = SearchMosaic.Render(patterned, study.paletteSrgb, study.viewingDistanceMetres);
            SearchMosaic.Image mosaicAgain = SearchMosaic.Render(patterned, study.paletteSrgb, study.viewingDistanceMetres);
            Check(mosaic.pixels.Length == mosaic.width * mosaic.height && mosaic.width == patterned.mosaicTextureWidth,
                "The mosaic fills its texture");
            bool sameMosaic = true;
            for (int i = 0; i < mosaic.pixels.Length && sameMosaic; i += 97)
                sameMosaic = mosaic.pixels[i].r == mosaicAgain.pixels[i].r && mosaic.pixels[i].g == mosaicAgain.pixels[i].g
                    && mosaic.pixels[i].b == mosaicAgain.pixels[i].b;
            Check(sameMosaic, "The mosaic is the same on every render");
            Check((mosaic.meanSrgb - mosaicPlan.backgroundSrgb).magnitude < .06f,
                "The mosaic mean is close to the uniform background");
            SearchBackgroundRecord record = SearchMosaic.Describe(mosaic, mosaicPlan);
            Check(record.itemSurroundSrgb.Length == mosaicPlan.items.Length, "Every disc has a recorded surround");
            bool rejectedGrid = false;
            try
            {
                new SearchSettings { mosaicGrid = new Vector2Int(1, 26) }.Validate();
            }
            catch (ArgumentException)
            {
                rejectedGrid = true;
            }
            Check(rejectedGrid, "A mosaic grid with one column is rejected");

            // Large radii must be handled by exclusions and never by leaving the gamut.
            var wide = new SearchSettings { axisSpace = AxisSpace.Rgb, axisId = 7, targetProfile = TargetProfile.Step };
            float[] radii = Enumerable.Repeat(.3f, 35).ToArray();
            SearchPlan widePlan = SearchProtocol.MakePlan("VERIFY", "debug", "verify", 1, study, wide, radii, "test");
            List<string> wideProblems = SearchProtocol.Verify(widePlan);
            Check(wideProblems.Count == 0, wideProblems.Count > 0 ? wideProblems[0] : "");
            Check(widePlan.main.exclusions.Length > 0, "Out-of-gamut offsets are excluded and recorded");

            Debug.Log($"Color Grain search verification passed for {plans} plans. Example: {SearchProtocol.Summary(first)}");
        }

        private static string Signature(SearchPlan plan) => string.Join("|",
            plan.items.Select(item => $"{item.xDegrees:R},{item.yDegrees:R},{item.backgroundMultiple:R}")
                .Concat(plan.main.blocks.Select(block => $"{block.colorId}@{block.startSeconds:R}"))
                .Concat(plan.main.targets.Select(target =>
                    $"{target.kind},{target.itemId},{target.onsetSeconds:R},{target.endSeconds:R},{target.signedMultiple:R},"
                    + $"{target.sizeIncrement:R},{target.riseSeconds:R},{target.holdSeconds:R}")));

        private static void Check(bool condition, string description)
        {
            if (!condition)
                throw new InvalidOperationException("Color Grain search verification failed: " + description);
        }
    }
}
