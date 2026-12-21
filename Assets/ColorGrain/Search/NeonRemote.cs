using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ColorGrain.Search
{
    // One monotonic clock for every log file: UTC at start-up plus a stopwatch.
    internal static class SearchClock
    {
        private static readonly double AnchorUnixMs = (DateTime.UtcNow.Ticks - 621355968000000000L) / 10000.0;
        private static readonly Stopwatch Watch = Stopwatch.StartNew();

        public static double UnixMs => AnchorUnixMs + Watch.Elapsed.TotalMilliseconds;
    }

    [Serializable]
    internal sealed class ClockSample
    {
        public double unixMs;
        // Local clock minus Companion clock, from the exchanges with the shortest round trips.
        public double offsetMs;
        public double roundTripMs;
        public int exchanges;
    }

    [Serializable]
    internal sealed class RemoteMessage
    {
        public double unixMs;
        public string kind;
        public string name;
        public bool ok;
        public string detail;
    }

    // Minimal client for the Neon Companion real-time API: events, recording control and
    // the time echo service. Everything runs off the main thread and failure is never fatal.
    internal sealed class NeonRemote : IDisposable
    {
        private const int EchoExchanges = 20;
        private const int EchoKept = 5;

        private readonly string host;
        private readonly int httpPort;
        private readonly int echoPort;
        private readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();
        private long offsetBits = BitConverter.DoubleToInt64Bits(double.NaN);

        public readonly ConcurrentQueue<ClockSample> ClockSamples = new ConcurrentQueue<ClockSample>();
        public readonly ConcurrentQueue<RemoteMessage> Messages = new ConcurrentQueue<RemoteMessage>();
        public string Host => host;

        public NeonRemote(string host, int httpPort, int echoPort)
        {
            this.host = host;
            this.httpPort = httpPort;
            this.echoPort = echoPort;
        }

        public void StartClockLoop(float intervalSeconds)
        {
            CancellationToken token = cancel.Token;
            Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        ClockSample sample = await MeasureOffset(token).ConfigureAwait(false);
                        Interlocked.Exchange(ref offsetBits, BitConverter.DoubleToInt64Bits(sample.offsetMs));
                        ClockSamples.Enqueue(sample);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch (Exception exception)
                    {
                        Report("clock", "time_echo", false, exception.Message);
                    }
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            });
        }

        // Time echo: send the local time as a big-endian 64-bit millisecond count; the phone
        // answers with that value followed by its own time in the same format.
        private async Task<ClockSample> MeasureOffset(CancellationToken token)
        {
            var offsets = new double[EchoExchanges];
            var roundTrips = new double[EchoExchanges];
            using (var client = new TcpClient { NoDelay = true })
            {
                await client.ConnectAsync(host, echoPort).ConfigureAwait(false);
                NetworkStream stream = client.GetStream();
                var request = new byte[8];
                var response = new byte[16];
                for (int i = 0; i < EchoExchanges; i++)
                {
                    double before = SearchClock.UnixMs;
                    WriteBigEndian(request, 0, (long)before);
                    await stream.WriteAsync(request, 0, request.Length, token).ConfigureAwait(false);
                    int read = 0;
                    while (read < response.Length)
                    {
                        int received = await stream.ReadAsync(response, read, response.Length - read, token)
                            .ConfigureAwait(false);
                        if (received == 0)
                            throw new IOException("The time echo connection closed.");
                        read += received;
                    }
                    double after = SearchClock.UnixMs;
                    if (ReadBigEndian(response, 0) != (long)before)
                        throw new InvalidDataException("The time echo reply does not match the request.");
                    roundTrips[i] = after - before;
                    offsets[i] = .5 * (before + after) - ReadBigEndian(response, 8);
                }
            }

            Array.Sort(roundTrips, offsets);
            double offset = 0;
            for (int i = 0; i < EchoKept; i++)
                offset += offsets[i];
            return new ClockSample
            {
                unixMs = SearchClock.UnixMs, offsetMs = offset / EchoKept, roundTripMs = roundTrips[0],
                exchanges = EchoExchanges
            };
        }

        // Marks the Companion recording. With a clock estimate the event carries the moment
        // of the call; without one the phone stamps it on arrival.
        public void SendEvent(string name)
        {
            double offset = BitConverter.Int64BitsToDouble(Interlocked.Read(ref offsetBits));
            string json = double.IsNaN(offset)
                ? "{\"name\":\"" + name + "\"}"
                : "{\"name\":\"" + name + "\",\"timestamp\":"
                    + ((long)((SearchClock.UnixMs - offset) * 1e6)).ToString(CultureInfo.InvariantCulture) + "}";
            Post("event", name, json);
        }

        public void StartRecording() => Post("recording:start", "recording:start", null);

        public void StopRecording() => Post("recording:stop_and_save", "recording:stop_and_save", null);

        private void Post(string endpoint, string name, string json)
        {
            string url = "http://" + host + ":" + httpPort.ToString(CultureInfo.InvariantCulture) + "/api/" + endpoint;
            CancellationToken token = cancel.Token;
            Task.Run(async () =>
            {
                try
                {
                    using (var content = new StringContent(json ?? "", Encoding.UTF8, "application/json"))
                    using (HttpResponseMessage response = await http.PostAsync(url, content, token).ConfigureAwait(false))
                    {
                        string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        Report(endpoint, name, response.IsSuccessStatusCode, text);
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception exception)
                {
                    Report(endpoint, name, false, exception.Message);
                }
            });
        }

        private void Report(string kind, string name, bool ok, string detail) => Messages.Enqueue(new RemoteMessage
        {
            unixMs = SearchClock.UnixMs, kind = kind, name = name, ok = ok, detail = detail
        });

        private static void WriteBigEndian(byte[] buffer, int start, long value)
        {
            for (int i = 0; i < 8; i++)
                buffer[start + i] = (byte)(value >> (8 * (7 - i)));
        }

        private static long ReadBigEndian(byte[] buffer, int start)
        {
            long value = 0;
            for (int i = 0; i < 8; i++)
                value = (value << 8) | buffer[start + i];
            return value;
        }

        public void Dispose()
        {
            cancel.Cancel();
            http.Dispose();
        }
    }
}
