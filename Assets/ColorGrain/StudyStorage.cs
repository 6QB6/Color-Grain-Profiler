using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ColorGrain
{
    [Serializable]
    public sealed class RunMetadata
    {
        public string participantId;
        public string dataMode;
        public AxisSpace axisSpace;
        public string runId;
        public string startedUtc;
        public string applicationVersion;
        public string unityVersion;
        public string platform;
        public string hmdModel;
        public string xrDisplay;
        public string xrTrackingOrigin;
        public string renderPipeline;
        public string graphicsApi;
        public float urpRenderScale;
        public int qualityLevel;
        public string projectColorSpace;
        public string stimulusColorSpace = "gamma-encoded sRGB [0,1]";
        public string outputTransfer;
        public string stereoMode;
        public int eyeTextureWidth;
        public int eyeTextureHeight;
        public bool hdr;
        public bool postProcessing;
        public bool msaaAllowed;
        public bool dynamicResolutionAllowed;
        public float mosaicColorCyclesPerSecond;
        public bool displayColorCalibrated;
        public string displayCalibrationNotes;
        public string inputMode;
    }

    [Serializable]
    public sealed class AlignmentRecord
    {
        public string runId;
        public string timestampUtc;
        public int sessionId;
        public bool practice;
        public float nominalDistanceMetres;
        public float actualEyeToPanelMetres;
        public float angleFromPanelNormalDegrees;
        public float gazeOffsetDegrees;
        public float estimatedMinimumOutlinePixels;
        public bool operatorConfirmedOutlineVisible;
        public Vector3 panelPosition;
        public Quaternion panelRotation;
        public Vector3 eyePosition;
    }

    public sealed class StudyStorage : IDisposable
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private readonly FileStream participantLock;
        private readonly string participantDirectory;
        private readonly TrialCheckpoint[] main;
        public readonly StudyPlan Plan;
        public readonly string RunId = DateTime.UtcNow.ToString("yyyyMMddTHHmmss", CultureInfo.InvariantCulture)
            + "-" + Guid.NewGuid().ToString("N");
        private string TrialsDirectory => Path.Combine(participantDirectory, "trials");
        private string PracticeDirectory => Path.Combine(participantDirectory, "practice", RunId);
        private string PracticeMarker => Path.Combine(participantDirectory, "practice_complete.json");
        public bool PracticeComplete => File.Exists(PracticeMarker);
        public bool HasMainProgress => FirstUnfinished > 0 || main[0] != null;
        public int FirstUnfinished { get; private set; }

        public StudyStorage(string root, string participant, string mode, StudySettings settings, AxisSpace space = AxisSpace.Rgb)
        {
            if (!Regex.IsMatch(participant, @"\A[A-Z0-9][A-Z0-9_-]{0,23}\z", RegexOptions.CultureInvariant)
                || Regex.IsMatch(participant, @"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z"))
                throw new ArgumentException("ID must contain 1 to 24 letters, digits, underscores or hyphens.");
            if (mode != "study" && mode != "debug")
                throw new ArgumentException("Unknown data mode.");

            string protocolRoot = space == AxisSpace.Oklch ? Path.Combine(root, "oklch-bcc-hue") : root;
            participantDirectory = Path.Combine(protocolRoot, mode, participant);
            Directory.CreateDirectory(participantDirectory);
            participantLock = new FileStream(Path.Combine(participantDirectory, "participant.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                string planPath = Path.Combine(participantDirectory, "plan.json");
                StudyPlan expected = StudyProtocol.MakePlan(participant, mode, settings, space);
                if (File.Exists(planPath))
                {
                    Plan = ReadJson<StudyPlan>(planPath);
                    ValidatePlan(expected);
                }
                else
                {
                    if (Directory.Exists(TrialsDirectory) && Directory.GetFiles(TrialsDirectory, "*.json").Length > 0)
                        throw new IOException("The participant has trial checkpoints but no plan.");
                    WriteNewJson(planPath, expected);
                    Plan = expected;
                }

                main = new TrialCheckpoint[Plan.trials.Length];
                for (int i = 0; i < main.Length; i++)
                {
                    main[i] = ReadCheckpoint(TrialsDirectory, Plan.trials[i]);
                    if (main[i] != null && i != FirstUnfinished)
                        throw new IOException("There is a gap in the participant's trial order.");
                    if (main[i]?.Complete == true)
                        FirstUnfinished++;
                }
                ExportDirections();
            }
            catch
            {
                participantLock.Dispose();
                throw;
            }
        }

        public void Dispose() => participantLock.Dispose();

        public void SaveRun(RunMetadata record)
        {
            record.participantId = Plan.participantId;
            record.dataMode = Plan.dataMode;
            record.axisSpace = Plan.axisSpace;
            record.runId = RunId;
            WriteNewJson(Path.Combine(participantDirectory, "runs", RunId + ".json"), record);
        }

        public void SaveAlignment(AlignmentRecord record)
        {
            record.runId = RunId;
            string filename = RunId + "-" + Guid.NewGuid().ToString("N") + ".json";
            WriteNewJson(Path.Combine(participantDirectory, "alignments", filename), record);
        }

        public TrialCheckpoint BeginPractice()
        {
            return NewCheckpoint(StudyProtocol.MakeTrial(new Vector3(.45f, .53f, .42f), 0, Plan.axisSpace == AxisSpace.Oklch ? 1 : 4, Plan.axisSpace),
                "practice", 1);
        }

        public TrialCheckpoint GetOrBeginMain(int index)
        {
            if (index != FirstUnfinished)
                throw new InvalidOperationException("Main trials must follow the persisted plan.");
            if (main[index] != null)
                return main[index];
            var checkpoint = NewCheckpoint(Plan.trials[index], Plan.dataMode, Plan.repeatsPerSide);
            if (index > 0)
                checkpoint.mosaicSeconds = main[index - 1].mosaicSeconds;
            return checkpoint;
        }

        public void SaveTrial(TrialCheckpoint checkpoint)
        {
            bool practice = checkpoint.dataMode == "practice";
            if (!practice && checkpoint.trial.trialId != FirstUnfinished + 1)
                throw new InvalidOperationException("This main trial has already been saved as complete.");

            string directory = practice ? PracticeDirectory : TrialsDirectory;
            int previousRevision = checkpoint.revision;
            checkpoint.revision++;
            string path = SlotPath(directory, checkpoint.trial.trialId, checkpoint.revision % 2);
            // The other slot always retains the last committed revision while this slot is replaced.
            try
            {
                Commit(path, JsonUtility.ToJson(checkpoint, true), true);
            }
            catch
            {
                checkpoint.revision = previousRevision;
                throw;
            }

            if (practice)
            {
                if (checkpoint.Complete && !PracticeComplete)
                    WriteNewJson(PracticeMarker, new PracticeCompletion { runId = RunId, timestampUtc = StudyProtocol.UtcNow() });
            }
            else
            {
                main[checkpoint.trial.trialId - 1] = checkpoint;
                if (checkpoint.Complete)
                {
                    FirstUnfinished++;
                    ExportDirections();
                }
            }
        }

        private TrialCheckpoint NewCheckpoint(TrialSpec trial, string mode, int repeats)
        {
            return new TrialCheckpoint
            {
                trial = trial, participantId = Plan.participantId, dataMode = mode, repeatsPerSide = repeats
            };
        }

        private void ValidatePlan(StudyPlan expected)
        {
            if (Plan.schemaVersion != expected.schemaVersion || Plan.axisSpace != expected.axisSpace
                || Plan.searchMultiplier != expected.searchMultiplier || Plan.searchGamutFraction != expected.searchGamutFraction
                || Plan.participantId != expected.participantId
                || Plan.dataMode != expected.dataMode || Plan.trials == null
                || Plan.trials.Length != expected.trials.Length || Plan.repeatsPerSide != expected.repeatsPerSide
                || Plan.trialsPerSession != expected.trialsPerSession || Plan.orderingSeed != expected.orderingSeed
                || Plan.mosaicSeed != expected.mosaicSeed || Plan.innerDiameterDegrees != expected.innerDiameterDegrees
                || Plan.outerDiameterDegrees != expected.outerDiameterDegrees || Plan.outlineArcminutes != expected.outlineArcminutes
                || JsonUtility.ToJson(Plan.settings) != JsonUtility.ToJson(expected.settings))
                throw new IOException("The saved study plan does not match the scene settings. Restore the original settings or use a new ID.");

            for (int i = 0; i < Plan.trials.Length; i++)
                if (JsonUtility.ToJson(Plan.trials[i]) != JsonUtility.ToJson(expected.trials[i]))
                    throw new IOException("The saved trial order or axis definitions differ from this protocol version.");
        }

        private TrialCheckpoint ReadCheckpoint(string directory, TrialSpec spec)
        {
            TrialCheckpoint latest = null;
            for (int slot = 0; slot < 2; slot++)
            {
                string path = SlotPath(directory, spec.trialId, slot);
                if (!File.Exists(path))
                    continue;
                TrialCheckpoint current = ReadJson<TrialCheckpoint>(path);
                if (current.revision < 1 || current.revision % 2 != slot
                    || JsonUtility.ToJson(current.trial) != JsonUtility.ToJson(spec)
                    || current.participantId != Plan.participantId || current.dataMode != Plan.dataMode
                    || current.repeatsPerSide != Plan.repeatsPerSide || current.events == null
                    || current.stageIndex < 0 || current.stageIndex > 2 + 2 * current.repeatsPerSide)
                    throw new IOException("Invalid trial checkpoint: " + path);
                if (latest == null || current.revision > latest.revision)
                    latest = current;
            }
            return latest;
        }

        private void ExportDirections()
        {
            bool oklch = Plan.axisSpace == AxisSpace.Oklch;
            // Indexed by original BCC ID minus one. Only achromatic entries are zero.
            string[] radii = null;
            if (oklch)
            {
                var sources = StudyProtocol.ReferenceColors();
                radii = sources.ConvertAll(c => OklchProtocol.IsNeutral(c) ? "0" : "null").ToArray();
            }
            var csv = new StringBuilder("participant_id,session_id,trial_id,color_id,axis_id,");
            if (oklch)
                csv.Append("axis_name,");
            csv.Append("n_plus,n_minus,t_plus,t_minus,r,status\n");
            foreach (TrialCheckpoint checkpoint in main)
            {
                if (checkpoint?.Complete != true)
                    continue;
                var plus = new List<float>();
                var minus = new List<float>();
                foreach (TrialEvent response in checkpoint.events)
                    if (response.valid && response.eventType == "turning_point")
                        (response.side > 0 ? plus : minus).Add(response.t);

                bool ok = plus.Count == Plan.repeatsPerSide && minus.Count == Plan.repeatsPerSide;
                float tPlus = plus.Count == Plan.repeatsPerSide ? Median(plus) : 0f;
                float tMinus = minus.Count == Plan.repeatsPerSide ? Median(minus) : 0f;
                TrialSpec trial = checkpoint.trial;
                if (oklch && ok)
                    radii[trial.colorId - 1] = Format((tPlus - tMinus) * .5f);
                csv.Append(Plan.participantId).Append(',').Append(trial.sessionId).Append(',').Append(trial.trialId)
                    .Append(',').Append(trial.colorId).Append(',').Append(trial.axisId).Append(',');
                if (oklch)
                    csv.Append(trial.axisName).Append(',');
                csv.Append(plus.Count).Append(',').Append(minus.Count).Append(',')
                    .Append(plus.Count == Plan.repeatsPerSide ? Format(tPlus) : "").Append(',')
                    .Append(minus.Count == Plan.repeatsPerSide ? Format(tMinus) : "").Append(',')
                    .Append(ok ? Format((tPlus - tMinus) * .5f) : "").Append(',')
                    .Append(ok ? "ok\n" : "insufficient_valid_turning_points\n");
            }
            if (oklch)
                Commit(Path.Combine(participantDirectory, "reference_radii.json"),
                    "[" + string.Join(",", radii) + "]", true);
            // This is a derived export and is rebuilt from the committed checkpoints on every open.
            Commit(Path.Combine(participantDirectory, "direction_summary.csv"), csv.ToString(), true);
        }

        public static float Median(List<float> values)
        {
            values.Sort();
            int mid = values.Count / 2;
            return values.Count % 2 == 0 ? (values[mid - 1] + values[mid]) * .5f : values[mid];
        }

        private static string Format(float number) => number.ToString("R", CultureInfo.InvariantCulture);

        private static string SlotPath(string directory, int trialId, int slot) =>
            Path.Combine(directory, $"trial-{trialId:D3}.{slot}.json");

        private static T ReadJson<T>(string path) where T : class =>
            JsonUtility.FromJson<T>(File.ReadAllText(path, Utf8)) ?? throw new IOException("Unreadable JSON: " + path);

        private static void WriteNewJson<T>(string path, T data) => Commit(path, JsonUtility.ToJson(data, true), false);

        private static void Commit(string path, string content, bool replaceOld)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = Utf8.GetBytes(content);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (replaceOld)
                    File.Delete(path);
                File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        [Serializable]
        private sealed class PracticeCompletion
        {
            public string runId;
            public string timestampUtc;
        }
    }
}
