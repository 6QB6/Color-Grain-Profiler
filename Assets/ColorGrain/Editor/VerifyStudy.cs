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
                && StudyProtocol.SessionCount(35) == 1 && StudyProtocol.TrialsInSession(35, 1) == 35
                && StudyProtocol.SessionCount(245) == 5 && StudyProtocol.TrialsInSession(245, 5) == 49,
                "An axis subset yields one session of 35 trials");
            var all = new StudySettings { axisIds = new[] { 3, 1, 2, 7, 6, 5, 4 } };
            Check(StudyProtocol.MakePlan("VERIFY", "debug", all).trials
                .Select(trial => (trial.colorId, trial.axisId))
                .SequenceEqual(plan.trials.Select(trial => (trial.colorId, trial.axisId))),
                "Listing all seven axes reproduces the default order");

            string root = Path.Combine(Path.GetTempPath(), "color-grain-verification-" + Guid.NewGuid().ToString("N"));
            try
            {
                VerifyResume(root, settings);
                VerifyCensoring();
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
            Debug.Log("Color Grain verification passed: 35 unique colors, 245 pairs, 5×49 sessions, unit axes, gamut, durable resume, censoring.");
        }

        private static void VerifyResume(string root, StudySettings settings)
        {
            TrialSpec[] order;
            using (var store = new StudyStorage(root, "VERIFY", "debug", settings))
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

            using (var store = new StudyStorage(root, "VERIFY", "debug", settings))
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

            using (var store = new StudyStorage(root, "VERIFY", "debug", settings))
                Check(store.FirstUnfinished == 1 && store.GetOrBeginMain(1).t == 0f
                    && store.GetOrBeginMain(1).events.Count == 0 && store.PracticeComplete,
                    "Completed trial stays committed and next trial starts at the reference");
            string[] csv = File.ReadAllLines(Path.Combine(root, "debug", "VERIFY", "direction_summary.csv"));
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
            float target = trial.Side > 0 ? .061f : -.043f;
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
