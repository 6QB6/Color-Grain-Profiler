using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ColorGrain.Editor
{
    public static class VerifyStudy
    {
        [MenuItem("Tools/Color Grain/Verify Protocol and Resume")]
        public static void Run()
        {
            var settings = new StudySettings();
            settings.Validate();
            List<Vector3> colors = StudyProtocol.ReferenceColors();
            Check(colors.Count == 35 && colors.Distinct().Count() == 35, "35 unique BCC colors");
            StudyPlan plan = StudyProtocol.MakePlan("VERIFY", "debug", settings);
            Check(plan.trials.Length == 245
                && plan.trials.Select(trial => (trial.colorId, trial.axisId)).Distinct().Count() == 245,
                "Every color/axis pair appears once");
            Check(plan.trials.GroupBy(trial => trial.sessionId).Count() == 5
                && plan.trials.GroupBy(trial => trial.sessionId).All(group => group.Count() == 49),
                "Five sessions of 49 trials");
            foreach (TrialSpec trial in plan.trials)
            {
                const float t = .10f;
                Vector3 displacement = trial.referenceSrgb + t * trial.unitAxis - trial.referenceSrgb;
                Check(Mathf.Abs(displacement.magnitude - t) < .000001f, "Scalar t equals sRGB movement");
                Check(StudyProtocol.InGamut(trial.referenceSrgb + trial.tMin * trial.unitAxis)
                    && StudyProtocol.InGamut(trial.referenceSrgb + trial.tMax * trial.unitAxis),
                    "Scalar gamut endpoints stay in gamut");
            }

            var single = new StudySettings { axisIds = new[] { 7 } };
            single.Validate();
            StudyPlan singlePlan = StudyProtocol.MakePlan("VERIFY", "debug", single);
            Check(singlePlan.trials.Length == 35 && singlePlan.trials.All(trial => trial.axisId == 7)
                && singlePlan.trials.Select(trial => trial.colorId).Distinct().Count() == 35
                && singlePlan.trials.All(trial => trial.sessionId == 1)
                && singlePlan.SessionCount == 1 && singlePlan.SessionLength(1) == 35
                && plan.SessionCount == 5 && plan.SessionLength(5) == 49,
                "An axis subset yields one session of 35 trials");
            var all = new StudySettings { axisIds = new[] { 3, 1, 2, 7, 6, 5, 4 } };
            Check(StudyProtocol.MakePlan("VERIFY", "debug", all).trials
                .Select(trial => (trial.colorId, trial.axisId))
                .SequenceEqual(plan.trials.Select(trial => (trial.colorId, trial.axisId))),
                "Listing all seven axes reproduces the default order");

            string root = Path.Combine(Path.GetTempPath(), "color-grain-verification-" + Guid.NewGuid().ToString("N"));
            try
            {
                VerifyResume(root, settings, AxisSpace.Rgb);
                VerifyOklch(settings);
                VerifyResume(root, settings, AxisSpace.Oklch);
                VerifyCensoring();
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
            Debug.Log("Color Grain verification passed for RGB and OKLCH trial plans, gamut, resume and censoring.");
        }

        private static void VerifyOklch(StudySettings settings)
        {
            StudyPlan plan = StudyProtocol.MakePlan("VERIFY", "debug", settings, AxisSpace.Oklch);
            Check(plan.trials.Length == 185 && plan.SessionCount == 4 && plan.SessionLength(4) == 38,
                "OKLCH session sizes");
            var hue = new StudySettings { oklchAxisIds = new[] { 1 } };
            hue.Validate();
            StudyPlan huePlan = StudyProtocol.MakePlan("VERIFY", "debug", hue, AxisSpace.Oklch);
            Check(huePlan.trials.Length == 30 && huePlan.trials.All(trial => trial.axisName == "Hue")
                && huePlan.trials.Select(trial => trial.colorId).Distinct().Count() == 30
                && huePlan.SessionCount == 1 && huePlan.SessionLength(1) == 30,
                "A hue-only OKLCH plan has one session of 30 chromatic references");
            var lightness = new StudySettings { oklchAxisIds = new[] { 3 } };
            Check(StudyProtocol.MakePlan("VERIFY", "debug", lightness, AxisSpace.Oklch).trials.Length == 35,
                "A lightness-only OKLCH plan covers all 35 references");
            var allSix = new StudySettings { oklchAxisIds = new[] { 6, 5, 4, 3, 2, 1 } };
            Check(StudyProtocol.MakePlan("VERIFY", "debug", allSix, AxisSpace.Oklch).trials
                .Select(trial => (trial.colorId, trial.axisId))
                .SequenceEqual(plan.trials.Select(trial => (trial.colorId, trial.axisId))),
                "Listing all six OKLCH axes reproduces the default order");
            foreach (var color in plan.trials.GroupBy(trial => trial.colorId))
            {
                bool neutral = color.First().referenceOklch.y == 0f;
                Check(neutral ? color.Count() == 1 && color.First().axisName == "Lightness"
                    : color.Select(trial => trial.axisId).Distinct().Count() == 6, "OKLCH axis coverage");
            }
            foreach (TrialSpec trial in plan.trials)
            {
                Vector3 tangent = new Vector3(trial.oklchStep.z * trial.referenceOklch.y,
                    trial.oklchStep.y, trial.oklchStep.x);
                Check((tangent - trial.unitAxis).magnitude < .000001f, "OKLCH equal local Oklab contributions");
                Check(trial.ComparisonAt(0f).Equals(trial.referenceSrgb), "Exact reference at zero");
                Check(trial.tMin < -StudyProtocol.MinimumSignedAdjustment
                    && trial.tMax > StudyProtocol.MinimumSignedAdjustment, "OKLCH supports both response directions");
                for (int i = 0; i <= 16; i++)
                {
                    float t = i == 16 ? trial.tMax : trial.tMin + (trial.tMax - trial.tMin) * (i / 16f);
                    Check(StudyProtocol.InGamut(trial.ComparisonAt(t)), "OKLCH trajectory stays inside sRGB gamut");
                }
            }
        }

        private static void VerifyResume(string root, StudySettings settings, AxisSpace space)
        {
            TrialSpec[] order;
            using (var store = new StudyStorage(root, "VERIFY", "debug", settings, space))
            {
                order = store.Plan.trials;
                var practice = store.BeginPractice();
                for (int i = 0; i < 4; i++)
                    Accept(practice);
                store.SaveTrial(practice);
                Check(store.PracticeComplete && store.FirstUnfinished == 0, "Practice is isolated");

                TrialCheckpoint trial = store.GetOrBeginMain(0);
                Check(!trial.Respond(false, store.RunId, 1.25f, out _), "Center cannot be confirmed");
                for (int i = 0; i < 5; i++)
                {
                    Accept(trial);
                    store.SaveTrial(trial);
                }
            }

            using (var store = new StudyStorage(root, "VERIFY", "debug", settings, space))
            {
                Check(store.Plan.trials.Select(trial => (trial.colorId, trial.axisId))
                    .SequenceEqual(order.Select(trial => (trial.colorId, trial.axisId))), "Order survives restart");
                TrialCheckpoint trial = store.GetOrBeginMain(0);
                Check(trial.stageIndex == 5 && trial.events.Count == 5 && trial.t > 0f,
                    "Trial resumes on the next side with five unique committed events");
                while (!trial.Complete)
                {
                    Accept(trial);
                    store.SaveTrial(trial);
                }
                Check(trial.events.Count(item => item.valid) == 10 && store.FirstUnfinished == 1,
                    "Exactly ten valid turning points advance once");
            }

            using (var store = new StudyStorage(root, "VERIFY", "debug", settings, space))
                Check(store.FirstUnfinished == 1 && store.GetOrBeginMain(1).t == 0f
                    && store.GetOrBeginMain(1).events.Count == 0 && store.PracticeComplete,
                    "Completed trial stays committed and next trial starts at the reference");
            string protocolRoot = space == AxisSpace.Oklch ? Path.Combine(root, "oklch") : root;
            string[] csv = File.ReadAllLines(Path.Combine(protocolRoot, "debug", "VERIFY", "direction_summary.csv"));
            Check(csv.Length == 2 && csv[1].EndsWith(",ok"), "Direction export has one completed trial");
        }

        private static void VerifyCensoring()
        {
            var checkpoint = new TrialCheckpoint
            {
                trial = StudyProtocol.MakeTrial(Vector3.one * .5f, 1, 4),
                repeatsPerSide = 1, participantId = "VERIFY", dataMode = "debug"
            };
            Accept(checkpoint);
            Accept(checkpoint);
            checkpoint.Move(10f);
            Check(checkpoint.RecordBoundary("verify", 1.25f) && !checkpoint.RecordBoundary("verify", 1.25f),
                "Gamut contact is reported only once per side in a phase");
            Check(!checkpoint.Respond(false, "verify", 1.25f, out _), "A gamut endpoint cannot be accepted");
            Check(checkpoint.Respond(true, "verify", 1.25f, out _)
                && checkpoint.events.Last().eventType == "gamut_censored" && !checkpoint.events.Last().valid,
                "Explicit gamut censor is stored as invalid");
        }

        private static void Accept(TrialCheckpoint trial)
        {
            float target = trial.Side > 0 ? Mathf.Min(.061f, trial.trial.tMax * .5f)
                : Mathf.Max(-.043f, trial.trial.tMin * .5f);
            trial.Move(target - trial.t);
            float t = trial.t;
            Check(trial.Respond(false, "verify", 1.25f, out _), "Response on the requested side");
            Check(trial.t == t, "Response retains the participant's position");
            if (!trial.Complete)
                Check(!trial.Respond(false, "verify", 1.25f, out _), "Same-side repeated submission is rejected");
        }

        private static void Check(bool condition, string description)
        {
            if (!condition)
                throw new InvalidOperationException("Color Grain verification failed: " + description);
        }
    }
}
