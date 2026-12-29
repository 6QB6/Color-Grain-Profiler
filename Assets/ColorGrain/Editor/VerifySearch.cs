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
            var axes = new[]
            {
                (AxisSpace.Oklch, 1, 30), (AxisSpace.Oklch, 2, 30), (AxisSpace.Oklch, 3, 35), (AxisSpace.Oklch, 5, 30),
                (AxisSpace.Rgb, 7, 35), (AxisSpace.Rgb, 4, 35), (AxisSpace.Rgb, 1, 35)
            };
            foreach ((AxisSpace space, int axisId, int colorCount) in axes)
                foreach (string participant in new[] { "VERIFY", "P001", "P002", "P003" })
                    for (int run = 1; run <= 2; run++)
                    {
                        var settings = new SearchSettings { axisSpace = space, axisId = axisId };
                        SearchPlan plan = SearchProtocol.MakePlan(participant, "debug", "verify", run, study, settings,
                            SearchProtocol.DefaultRadii(settings), "default");
                        List<string> problems = SearchProtocol.Verify(plan);
                        Check(problems.Count == 0, problems.Count > 0 ? problems[0] : "");
                        Check(plan.items.Length == settings.rowCounts.Sum(), "One disc per grid position");
                        // Gray references have no hue or chroma direction, as in the Profiler's OKLCH plan.
                        Check(plan.main.blocks.Length == colorCount
                            && plan.main.blocks.Select(block => block.colorId).Distinct().Count() == colorCount,
                            "Every reference color the axis supports has one block");
                        Check(plan.axisSpace == space && plan.axisId == axisId, "The plan records its axis");
                        // A target on its plateau shows the Profiler's comparison color at t = m * R.
                        var evaluator = new SearchEvaluator(plan, plan.main);
                        var srgb = new Vector3[plan.items.Length];
                        var diameters = new float[plan.items.Length];
                        foreach (SearchTarget target in plan.main.targets.Where(t => t.kind == SearchProtocol.ColorTarget).Take(40))
                        {
                            evaluator.Evaluate(target.onsetSeconds + settings.fadeInSeconds + .5f * settings.holdSeconds,
                                srgb, diameters);
                            if (evaluator.TransitionWeight > 0f)
                                continue;
                            ColorBlock block = plan.main.blocks[evaluator.BlockIndex];
                            TrialSpec trial = StudyProtocol.MakeTrial(block.referenceSrgb, block.colorId, axisId, space);
                            Check((trial.ComparisonAt(target.signedMultiple * block.radius) - srgb[target.itemId]).magnitude < 1e-6f,
                                "A plateau color equals the Profiler's comparison color");
                        }
                        first ??= plan;
                        plans++;
                    }

            // On the default hue axis some colors sit close to the gamut limit, and those offsets are dropped.
            Check(first.axisSpace == AxisSpace.Oklch && first.main.exclusions.Length > 0,
                "Hue offsets beyond the gamut limit are excluded and recorded");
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
            var wide = new SearchSettings { axisSpace = AxisSpace.Rgb, axisId = 7 };
            float[] radii = Enumerable.Repeat(.3f, 35).ToArray();
            SearchPlan widePlan = SearchProtocol.MakePlan("VERIFY", "debug", "verify", 1, study, wide, radii, "test");
            List<string> wideProblems = SearchProtocol.Verify(widePlan);
            Check(wideProblems.Count == 0, wideProblems.Count > 0 ? wideProblems[0] : "");
            Check(widePlan.main.exclusions.Length > 0, "Out-of-gamut offsets are excluded and recorded");

            // The envelope has no jumps at 120 Hz and the plateau is exact.
            var envelope = new SearchSettings();
            float previous = 0f;
            for (float t = 0f; t <= envelope.TargetLifeSeconds; t += 1f / 120f)
            {
                float weight = SearchProtocol.Weight(t, envelope);
                Check(Mathf.Abs(weight - previous) < .02f, "The target envelope is continuous");
                previous = weight;
            }
            Check(SearchProtocol.Weight(envelope.fadeInSeconds + .5f * envelope.holdSeconds, envelope) == 1f,
                "The plateau is at full strength");

            Debug.Log($"Color Grain search verification passed for {plans} plans. Example: {SearchProtocol.Summary(first)}");
        }

        private static string Signature(SearchPlan plan) => string.Join("|",
            plan.items.Select(item => $"{item.xDegrees:R},{item.yDegrees:R},{item.backgroundMultiple:R}")
                .Concat(plan.main.blocks.Select(block => $"{block.colorId}@{block.startSeconds:R}"))
                .Concat(plan.main.targets.Select(target =>
                    $"{target.kind},{target.itemId},{target.onsetSeconds:R},{target.signedMultiple:R},{target.sizeIncrement:R}")));

        private static void Check(bool condition, string description)
        {
            if (!condition)
                throw new InvalidOperationException("Color Grain search verification failed: " + description);
        }
    }
}
