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
            foreach (int axisId in new[] { 7, 4, 1 })
                foreach (string participant in new[] { "VERIFY", "P001", "P002", "P003" })
                    for (int run = 1; run <= 2; run++)
                    {
                        var settings = new SearchSettings { axisId = axisId };
                        SearchPlan plan = SearchProtocol.MakePlan(participant, "debug", "verify", run, study, settings,
                            SearchProtocol.DefaultRadii(settings), "default");
                        List<string> problems = SearchProtocol.Verify(plan);
                        Check(problems.Count == 0, problems.Count > 0 ? problems[0] : "");
                        Check(plan.items.Length == settings.rowCounts.Sum(), "One disc per grid position");
                        Check(plan.main.blocks.Select(block => block.colorId).Distinct().Count() == 35,
                            "Every reference color has one block");
                        first ??= plan;
                        plans++;
                    }

            // The schedule is a pure function of participant, run index and settings.
            var repeatSettings = new SearchSettings { axisId = first.axisId };
            SearchPlan repeat = SearchProtocol.MakePlan(first.participantId, "debug", "verify", first.runIndex, study,
                repeatSettings, SearchProtocol.DefaultRadii(repeatSettings), "default");
            Check(Signature(first) == Signature(repeat), "The same seed reproduces the schedule");
            SearchPlan retest = SearchProtocol.MakePlan(first.participantId, "debug", "verify", first.runIndex + 1, study,
                repeatSettings, SearchProtocol.DefaultRadii(repeatSettings), "default");
            Check(Signature(first) != Signature(retest), "A retest run gets a different schedule");

            // Large radii must be handled by exclusions and never by leaving the gamut.
            var wide = new SearchSettings();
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
