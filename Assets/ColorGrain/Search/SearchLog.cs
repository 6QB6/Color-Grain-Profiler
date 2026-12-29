using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ColorGrain.Search
{
    [Serializable]
    public sealed class ReferenceRadiiFile
    {
        // Must be "oklch" and 1: the radii belong to the OKLCH Hue axis.
        public string axisSpace;
        public int axisId;
        public string source;
        // One radius per reference color, in colorId order, in Oklab arc length as the Profiler
        // reports it. The same radii apply to every participant. Entries of the gray colors are ignored.
        public float[] radii;
    }

    [Serializable]
    public sealed class SearchRunMetadata
    {
        public string participantId;
        public string dataMode;
        public string runId;
        public int runIndex;
        public string startedUtc;
        public double startedUnixMs;
        public string applicationVersion;
        public string unityVersion;
        public string platform;
        public string hmdModel;
        public string xrDisplay;
        public float displayRefreshRate;
        public string renderPipeline;
        public string graphicsApi;
        public float urpRenderScale;
        public string projectColorSpace;
        public string stimulusColorSpace = "gamma-encoded sRGB [0,1]";
        public string stereoMode;
        public int eyeTextureWidth;
        public int eyeTextureHeight;
        public bool hdr;
        public bool postProcessing;
        public bool msaaAllowed;
        public bool dynamicResolutionAllowed;
        public bool displayColorCalibrated;
        public string displayCalibrationNotes;
        public string inputMode;
        public string gazeSource;
        public string neonHost;
        public string clock = "unix_ms columns are UTC at start-up plus a monotonic stopwatch";
    }

    [Serializable]
    public sealed class SearchRunSummary
    {
        public string finishedUtc;
        public bool completed;
        public int frames;
        public int taskFrames;
        public int longTaskFrames;
        public float longFrameMilliseconds;
        public int clampedChannelFrames;
        public int gazeSamples;
        public int clockSamples;
        public int responses;
    }

    [Serializable]
    public sealed class ValidationPoint
    {
        public int index;
        public float xDegrees;
        public float yDegrees;
        public double onsetUnixMs;
        public double offsetUnixMs;
        public int sampleCount;
        public float meanErrorDegrees;
    }

    [Serializable]
    public sealed class ValidationRecord
    {
        public string label;
        public bool realTimeGaze;
        public float meanErrorDegrees;
        public ValidationPoint[] points;
    }

    [Serializable]
    internal sealed class SearchEvent
    {
        public double unixMs;
        public int frame;
        public string name;
        public string detail;
    }

    // Append-only logs of one run under <participant>/search/<runId>/.
    internal sealed class SearchLog : IDisposable
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private readonly StreamWriter frames;
        private readonly StreamWriter targets;
        private readonly StreamWriter gaze;
        private readonly StreamWriter responses;
        private readonly StreamWriter sync;
        private readonly StreamWriter events;
        private readonly StringBuilder line = new StringBuilder(512);
        private readonly char[] buffer = new char[1024];

        public readonly string Directory;
        public readonly string RunId;
        public readonly int RunIndex;

        public static string ParticipantDirectory(string root, string mode, string participant)
        {
            if (!Regex.IsMatch(participant, @"\A[A-Z0-9][A-Z0-9_-]{0,23}\z", RegexOptions.CultureInvariant)
                || Regex.IsMatch(participant, @"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z"))
                throw new ArgumentException("ID must contain 1 to 24 letters, digits, underscores or hyphens.");
            if (mode != "study" && mode != "debug")
                throw new ArgumentException("Unknown data mode.");
            return Path.Combine(root, mode, participant);
        }

        // Each run of the same participant gets the next index, which also seeds its schedule.
        public static int NextRunIndex(string participantDirectory)
        {
            string search = Path.Combine(participantDirectory, "search");
            return System.IO.Directory.Exists(search) ? System.IO.Directory.GetDirectories(search).Length + 1 : 1;
        }

        // The task shows every participant the same radii. They come from this file in the data root,
        // which is separate from the reference_radii.json the Profiler writes for each participant.
        public const string ReferenceRadiiFileName = "search_reference_radii.json";
        // The name this file had before the Profiler began to write its own reference_radii.json.
        private const string FormerReferenceRadiiFileName = "reference_radii.json";

        public static float[] ReadReferenceRadii(string root, SearchSettings settings, out string source)
        {
            string path = Path.Combine(root, ReferenceRadiiFileName);
            float[] fallback = SearchProtocol.DefaultRadii(settings);
            source = "default " + settings.DefaultRadius.ToString("R", Invariant) + " for every color";
            if (!File.Exists(path))
            {
                // A file under the former name must not be skipped silently in favor of the default.
                if (File.Exists(Path.Combine(root, FormerReferenceRadiiFileName)))
                    throw new IOException(FormerReferenceRadiiFileName + " in the data root is no longer read. "
                        + "Rename it to " + ReferenceRadiiFileName + " or remove it.");
                return fallback;
            }
            ReferenceRadiiFile file = JsonUtility.FromJson<ReferenceRadiiFile>(File.ReadAllText(path, Utf8));
            if (file == null || !string.Equals(file.axisSpace, "oklch", StringComparison.OrdinalIgnoreCase)
                || file.axisId != 1 || file.radii == null || file.radii.Length != fallback.Length)
                throw new IOException(ReferenceRadiiFileName + " must list 35 radii with axisSpace \"oklch\" and axisId 1.");
            foreach (int colorId in SearchProtocol.SelectedColorIds(settings))
                if (!(file.radii[colorId - 1] > 0f))
                    throw new IOException(ReferenceRadiiFileName + " contains a radius that is not positive.");
            source = ReferenceRadiiFileName + (string.IsNullOrEmpty(file.source) ? "" : ": " + file.source);
            return file.radii;
        }

        public static string NewRunId(int runIndex) => runIndex.ToString("D2", Invariant) + "-"
            + DateTime.UtcNow.ToString("yyyyMMddTHHmmss", Invariant) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);

        public SearchLog(string participantDirectory, int runIndex, string runId)
        {
            RunIndex = runIndex;
            RunId = runId;
            Directory = Path.Combine(participantDirectory, "search", RunId);
            System.IO.Directory.CreateDirectory(Directory);
            frames = Open("frames.csv", "frame,unix_ms,unity_s,delta_ms,stage,step,phase,task_s,block,color_id,"
                + "transition,base_r,base_g,base_b,radius,active_targets,clamped,array_visibility,"
                + "head_x,head_y,head_z,head_qx,head_qy,head_qz,head_qw,eye_to_panel_m");
            // level is what the target shows in this frame: the signed multiple of its disc for a
            // color target and the fractional diameter increase for a size target.
            targets = Open("targets_state.csv", "frame,phase,target_id,weight,level");
            gaze = Open("gaze_rt.csv", "frame,unix_ms,device_ms,worn,origin_head_x,origin_head_y,origin_head_z,"
                + "dir_head_x,dir_head_y,dir_head_z,on_panel,panel_x_deg,panel_y_deg");
            // One row per found-it press. input_unity_s is the Input System's time stamp of the device
            // state that carried the press, on the unity_s time line, or -1 when it is unknown.
            responses = Open("responses.csv", "frame,unix_ms,unity_s,input_unity_s,control,phase,task_s,block,"
                + "color_id,transition,array_visibility,active_targets,target_ids");
            sync = Open("sync.jsonl", null);
            events = Open("events.jsonl", null);
        }

        private StreamWriter Open(string name, string header)
        {
            var writer = new StreamWriter(new FileStream(Path.Combine(Directory, name), FileMode.CreateNew,
                FileAccess.Write, FileShare.Read), Utf8, 1 << 16);
            if (header != null)
                writer.Write(header + "\n");
            return writer;
        }

        public void WriteJson<T>(string name, T data) =>
            File.WriteAllText(Path.Combine(Directory, name), JsonUtility.ToJson(data, true), Utf8);

        public void Event(int frame, string name, string detail = "")
        {
            events.Write(JsonUtility.ToJson(new SearchEvent
            {
                unixMs = SearchClock.UnixMs, frame = frame, name = name, detail = detail
            }));
            events.Write('\n');
        }

        public void Sync(ClockSample sample)
        {
            sync.Write(JsonUtility.ToJson(sample));
            sync.Write('\n');
        }

        public void Remote(RemoteMessage message)
        {
            events.Write(JsonUtility.ToJson(message));
            events.Write('\n');
        }

        public void Frame(int frame, double unixMs, double unitySeconds, float deltaMs, string stage, string step,
            string phase, double taskSeconds, SearchEvaluator evaluator, int colorId, float arrayVisibility,
            Transform head, float eyeToPanel)
        {
            line.Length = 0;
            line.Append(frame).Append(',');
            Number(unixMs, "F3").Append(',');
            Number(unitySeconds, "F5").Append(',');
            Number(deltaMs, "F3").Append(',');
            line.Append(stage).Append(',').Append(step).Append(',').Append(phase).Append(',');
            if (evaluator != null)
            {
                Number(taskSeconds, "F5").Append(',');
                line.Append(evaluator.BlockIndex).Append(',').Append(colorId).Append(',');
                Number(evaluator.TransitionWeight, "F5").Append(',');
                Vector3 color = evaluator.BaseSrgb;
                Number(color.x, "F6").Append(',');
                Number(color.y, "F6").Append(',');
                Number(color.z, "F6").Append(',');
                Number(evaluator.Radius, "F6").Append(',');
                line.Append(evaluator.ActiveTargets.Count).Append(',').Append(evaluator.ClampedChannels).Append(',');
                Number(arrayVisibility, "F4").Append(',');
            }
            else
                line.Append(",,,,,,,,,,,");
            Vector3 position = head.position;
            Quaternion rotation = head.rotation;
            Number(position.x, "F5").Append(',');
            Number(position.y, "F5").Append(',');
            Number(position.z, "F5").Append(',');
            Number(rotation.x, "F6").Append(',');
            Number(rotation.y, "F6").Append(',');
            Number(rotation.z, "F6").Append(',');
            Number(rotation.w, "F6").Append(',');
            Number(eyeToPanel, "F4").Append('\n');
            Flush(frames);
        }

        public void TargetStates(int frame, string phase, SearchEvaluator evaluator)
        {
            for (int i = 0; i < evaluator.ActiveTargets.Count; i++)
            {
                line.Length = 0;
                line.Append(frame).Append(',').Append(phase).Append(',').Append(evaluator.ActiveTargets[i]).Append(',');
                Number(evaluator.ActiveWeights[i], "F5").Append(',');
                Number(evaluator.ActiveLevels[i], "F5").Append('\n');
                Flush(targets);
            }
        }

        public void Response(int frame, double unixMs, double unitySeconds, double inputUnitySeconds, string control,
            string phase, double taskSeconds, SearchEvaluator evaluator, int colorId, float arrayVisibility)
        {
            line.Length = 0;
            line.Append(frame).Append(',');
            Number(unixMs, "F3").Append(',');
            Number(unitySeconds, "F5").Append(',');
            Number(inputUnitySeconds, "F5").Append(',');
            line.Append(control.Replace(',', ';')).Append(',').Append(phase).Append(',');
            Number(taskSeconds, "F5").Append(',');
            if (evaluator != null)
            {
                line.Append(evaluator.BlockIndex).Append(',').Append(colorId).Append(',');
                Number(evaluator.TransitionWeight, "F5").Append(',');
                Number(arrayVisibility, "F4").Append(',');
                line.Append(evaluator.ActiveTargets.Count).Append(',');
                // Targets on screen in this frame, by targetId, joined with a vertical bar.
                for (int i = 0; i < evaluator.ActiveTargets.Count; i++)
                    line.Append(i == 0 ? "" : "|").Append(evaluator.ActiveTargets[i]);
            }
            else
                line.Append(",,,,");
            line.Append('\n');
            Flush(responses);
        }

        public void Gaze(int frame, double unixMs, GazeSource.Sample sample, bool onPanel, Vector2 panelDegrees)
        {
            line.Length = 0;
            line.Append(frame).Append(',');
            Number(unixMs, "F3").Append(',');
            Number(sample.deviceTimestampMs, "F3").Append(',');
            line.Append(sample.worn ? '1' : '0').Append(',');
            Number(sample.originHead.x, "F5").Append(',');
            Number(sample.originHead.y, "F5").Append(',');
            Number(sample.originHead.z, "F5").Append(',');
            Number(sample.directionHead.x, "F6").Append(',');
            Number(sample.directionHead.y, "F6").Append(',');
            Number(sample.directionHead.z, "F6").Append(',');
            line.Append(onPanel ? '1' : '0').Append(',');
            if (onPanel)
            {
                Number(panelDegrees.x, "F4").Append(',');
                Number(panelDegrees.y, "F4");
            }
            else
                line.Append(',');
            line.Append('\n');
            Flush(gaze);
        }

        private StringBuilder Number(double value, string format) => line.Append(value.ToString(format, Invariant));

        private void Flush(StreamWriter writer)
        {
            int length = Mathf.Min(line.Length, buffer.Length);
            line.CopyTo(0, buffer, 0, length);
            writer.Write(buffer, 0, length);
        }

        // Hands buffered lines to the operating system. With durable set, also waits for the disk.
        public void Flush(bool durable)
        {
            foreach (StreamWriter writer in new[] { frames, targets, gaze, responses, sync, events })
            {
                writer.Flush();
                if (durable)
                    ((FileStream)writer.BaseStream).Flush(true);
            }
        }

        public void Dispose()
        {
            foreach (StreamWriter writer in new[] { frames, targets, gaze, responses, sync, events })
                writer.Dispose();
        }
    }
}
