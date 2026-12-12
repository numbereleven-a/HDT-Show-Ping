using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthstone_Deck_Tracker.API;
using Hearthstone_Deck_Tracker.Enums;
using Hearthstone_Deck_Tracker.Utility.Logging;

namespace ShowPing
{
    internal sealed class NetworkMonitor : IDisposable
    {
        private const int TimeoutMilliseconds = 1500;
        private const int FallbackLookupTimeoutMilliseconds = 1200;
        private const int PacketLossSampleSize = 10;
        private static readonly TimeSpan FallbackRefreshInterval = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan FallbackEmptyRetryInterval = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan FallbackFailureCooldown = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ErrorLogInterval = TimeSpan.FromMinutes(2);

        // Allow one replacement for a stuck WMI call, even across plugin reloads.
        private static readonly SemaphoreSlim LookupSlots = new SemaphoreSlim(2, 2);
        private TcpEndpointFinder tcpEndpointFinder = new TcpEndpointFinder();
        private object currentMatch;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly Queue<bool> pingHistory = new Queue<bool>();
        private readonly object sync = new object();
        private readonly object logSync = new object();
        private CancellationTokenSource activeRefreshCancellation;
        private int pingInProgress;
        private volatile bool disposed;
        private int settingsVersion;
        private string lastEndpointKey;
        private ShowPingSettings settings;
        private Endpoint cachedFallbackEndpoint;
        private Task<Endpoint> fallbackLookupTask;
        private DateTime nextFallbackRefreshUtc = DateTime.MinValue;
        private DateTime fallbackLookupBlockedUntilUtc = DateTime.MinValue;
        private DateTime nextHdtEndpointErrorLogUtc = DateTime.MinValue;
        private DateTime nextCheckErrorLogUtc = DateTime.MinValue;

        public NetworkMonitor(ShowPingSettings settings)
        {
            this.settings = settings.Clone();
            timer.Interval = TimeSpan.FromSeconds(this.settings.CheckIntervalSeconds);
            timer.Tick += Timer_Tick;
        }

        public event Action<NetworkSnapshot> SnapshotChanged;

        public void Start()
        {
            if (disposed)
                return;
            ApplySettings(settings);
        }

        public void ApplySettings(ShowPingSettings nextSettings)
        {
            if (disposed || nextSettings == null)
                return;

            bool enabled;
            lock (sync)
            {
                settings = nextSettings.Clone();
                timer.Interval = GetTimerInterval(settings);
                enabled = settings.HasDisplayData;
                if (!enabled)
                    settingsVersion++;
            }

            if (enabled)
            {
                if (!timer.IsEnabled)
                    timer.Start();
                _ = RefreshAsync();
            }
            else
            {
                timer.Stop();
                CancellationTokenSource cancellation;
                lock (sync)
                {
                    cancellation = TakeActiveRefreshCancellationLocked();
                    pingHistory.Clear();
                    lastEndpointKey = null;
                    ClearFallbackEndpointLocked();
                }
                CancelIgnoringDisposed(cancellation);
                Publish(NetworkSnapshot.Empty);
            }
        }

        public void Dispose()
        {
            disposed = true;
            timer.Stop();
            timer.Tick -= Timer_Tick;
            CancellationTokenSource cancellation;
            lock (sync)
            {
                cancellation = TakeActiveRefreshCancellationLocked();
                ClearFallbackEndpointLocked();
            }
            CancelIgnoringDisposed(cancellation);
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            _ = RefreshAsync();
        }

        private async Task RefreshAsync()
        {
            if (disposed || Interlocked.CompareExchange(ref pingInProgress, 1, 0) != 0)
                return;

            CancellationTokenSource runCancellation = null;
            var version = 0;
            try
            {
                lock (sync)
                {
                    if (disposed || !settings.HasDisplayData)
                        return;
                    version = settingsVersion;
                    runCancellation = new CancellationTokenSource();
                    activeRefreshCancellation = runCancellation;
                }

                var token = runCancellation.Token;
                var match = Core.Game?.CurrentGameStats;
                var active = HasActiveGame();
                lock (sync)
                {
                    if (!active || !ReferenceEquals(match, currentMatch))
                    {
                        currentMatch = active ? match : null;
                        pingHistory.Clear();
                        lastEndpointKey = null;
                        ClearFallbackEndpointLocked();
                    }
                }

                // Resume on the HDT dispatcher before checking the match again.
                var options = settings;
                var snapshot = active && (options.NeedsProbe || options.ShowEndpointIp)
                    ? await BuildSnapshotAsync(options.NeedsProbe, token)
                    : NetworkSnapshot.Empty;
                token.ThrowIfCancellationRequested();
                if (active && (!ReferenceEquals(match, Core.Game?.CurrentGameStats) || !HasActiveGame()))
                    snapshot = NetworkSnapshot.Empty;

                lock (sync)
                {
                    if (disposed || version != settingsVersion || !settings.HasDisplayData)
                        return;
                }

                Publish(snapshot);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                LogCheckErrorThrottled("ShowPing check error:\n" + ex);
                lock (sync)
                {
                    if (disposed || version != settingsVersion || !settings.HasDisplayData)
                        return;
                }
                Publish(NetworkSnapshot.Unavailable("error", GetRecordedFailurePercent(), null, 0, null));
            }
            finally
            {
                if (runCancellation != null)
                {
                    lock (sync)
                    {
                        if (ReferenceEquals(activeRefreshCancellation, runCancellation))
                            activeRefreshCancellation = null;
                    }
                    runCancellation.Dispose();
                }
                Interlocked.Exchange(ref pingInProgress, 0);
            }
        }

        private async Task<NetworkSnapshot> BuildSnapshotAsync(bool needsProbe, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var endpoint = await GetCurrentEndpointAsync(token).ConfigureAwait(false);
            if (endpoint == null)
            {
                var recordedFailurePercent = GetRecordedFailurePercent();
                return tcpEndpointFinder.IsAvailable
                    ? NetworkSnapshot.NoTarget("no target", recordedFailurePercent)
                    : NetworkSnapshot.NoTarget("tcp table unavailable", recordedFailurePercent);
            }

            ResetHistoryIfEndpointChanged(endpoint.Address, endpoint.Port);
            if (!needsProbe)
                return NetworkSnapshot.AddressOnly(endpoint);

            var probe = await MeasureTcpConnectAsync(endpoint.Address, endpoint.Port, token).ConfigureAwait(false);
            if (probe.Success)
            {
                RecordPingResult(true);
                return NetworkSnapshot.Success(probe.Milliseconds, GetFailurePercent(), endpoint.Address, endpoint.Port, probe.RemoteAddress);
            }

            if (probe.CountAsNetworkFailure)
            {
                InvalidateFallbackEndpointIfMatches(endpoint);
                RecordPingResult(false);
            }

            return NetworkSnapshot.Unavailable(probe.Status, GetRecordedFailurePercent(), endpoint.Address, endpoint.Port, probe.RemoteAddress);
        }

        private async Task<Endpoint> GetCurrentEndpointAsync(CancellationToken token)
        {
            var endpoint = TryGetHdtServerInfoEndpoint();
            if (endpoint != null)
            {
                lock (sync)
                    ClearFallbackEndpointLocked();
                return endpoint;
            }

            return await GetFallbackEndpointBoundedAsync(token).ConfigureAwait(false);
        }

        private async Task<Endpoint> GetFallbackEndpointBoundedAsync(CancellationToken token)
        {
            Task<Endpoint> lookup;
            lock (sync)
            {
                var now = DateTime.UtcNow;
                if (now < nextFallbackRefreshUtc)
                    return cachedFallbackEndpoint;

                // A successful probe does not prove that an expired endpoint still belongs to the game.
                cachedFallbackEndpoint = null;

                if (fallbackLookupTask != null && now >= fallbackLookupBlockedUntilUtc
                    && fallbackLookupBlockedUntilUtc != DateTime.MinValue)
                    ClearFallbackEndpointLocked();

                if (fallbackLookupTask != null)
                {
                    lookup = fallbackLookupTask;
                    if (!lookup.IsCompleted)
                        return cachedFallbackEndpoint;
                }
                else
                {
                    if (now < fallbackLookupBlockedUntilUtc)
                        return cachedFallbackEndpoint;

                    if (!LookupSlots.Wait(0))
                        return null;
                    var finder = new TcpEndpointFinder();
                    tcpEndpointFinder = finder;
                    lookup = Task.Run(() =>
                    {
                        try { return FindFallbackEndpoint(finder); }
                        finally { LookupSlots.Release(); }
                    });
                    fallbackLookupTask = lookup;
                }
            }

            var timeoutTask = Task.Delay(FallbackLookupTimeoutMilliseconds, token);
            var completed = await Task.WhenAny(lookup, timeoutTask).ConfigureAwait(false);
            if (completed != lookup)
            {
                ObserveFault(lookup);
                token.ThrowIfCancellationRequested();

                lock (sync)
                {
                    if (ReferenceEquals(fallbackLookupTask, lookup))
                        fallbackLookupBlockedUntilUtc = DateTime.UtcNow.Add(FallbackFailureCooldown);

                    return cachedFallbackEndpoint;
                }
            }

            try
            {
                var found = await lookup.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();

                lock (sync)
                {
                    if (!ReferenceEquals(fallbackLookupTask, lookup))
                        return cachedFallbackEndpoint;

                    fallbackLookupTask = null;
                    fallbackLookupBlockedUntilUtc = DateTime.MinValue;
                    cachedFallbackEndpoint = tcpEndpointFinder.IsAvailable ? found : null;
                    if (!tcpEndpointFinder.IsAvailable)
                    {
                        nextFallbackRefreshUtc = DateTime.UtcNow.Add(FallbackFailureCooldown);
                        fallbackLookupBlockedUntilUtc = nextFallbackRefreshUtc;
                    }
                    else
                    {
                        nextFallbackRefreshUtc = DateTime.UtcNow.Add(
                            cachedFallbackEndpoint != null ? FallbackRefreshInterval : FallbackEmptyRetryInterval);
                    }

                    return cachedFallbackEndpoint;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                token.ThrowIfCancellationRequested();
                LogCheckErrorThrottled("ShowPing fallback endpoint lookup failed:\n" + ex);
                lock (sync)
                {
                    if (ReferenceEquals(fallbackLookupTask, lookup))
                    {
                        fallbackLookupTask = null;
                        fallbackLookupBlockedUntilUtc = DateTime.UtcNow.Add(FallbackFailureCooldown);
                    }

                    return cachedFallbackEndpoint;
                }
            }
        }

        private static Endpoint FindFallbackEndpoint(TcpEndpointFinder finder)
        {
            var pids = GetHearthstonePids();
            string address;
            ushort port;
            if (finder.TryFindCurrentEndpoint(pids, out address, out port))
                return new Endpoint(address, port);

            return null;
        }

        private Endpoint TryGetHdtServerInfoEndpoint()
        {
            try
            {
                var game = Core.Game;
                if (game == null)
                    return null;

                var metaData = GetMemberValue(game, "MetaData");
                var serverInfo = metaData != null ? GetMemberValue(metaData, "ServerInfo") : null;
                if (serverInfo == null)
                    return null;

                var address = Convert.ToString(GetMemberValue(serverInfo, "Address"));
                var portValue = GetMemberValue(serverInfo, "Port");
                if (string.IsNullOrWhiteSpace(address) || portValue == null)
                    return null;

                var port = Convert.ToInt32(portValue);
                if (port <= 0 || port > 65535)
                    return null;

                IPAddress parsed;
                if (!IPAddress.TryParse(address.Trim('[', ']'), out parsed))
                    return null;
                if (parsed.IsIPv4MappedToIPv6)
                    parsed = parsed.MapToIPv4();
                if (parsed.AddressFamily != AddressFamily.InterNetwork)
                    return null;

                return new Endpoint(parsed.ToString(), (ushort)port);
            }
            catch (Exception ex)
            {
                LogHdtEndpointErrorThrottled(ex.Message);
                return null;
            }
        }

        private static object GetMemberValue(object source, string name)
        {
            var type = source.GetType();
            var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (property != null)
                return property.GetValue(source, null);

            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public);
            return field?.GetValue(source);
        }

        private static bool HasActiveGame()
        {
            var game = Core.Game;
            if (game == null)
                return false;

            if (game.IsInMenu || !game.IsRunning)
                return false;

            if (game.CurrentGameMode == GameMode.None)
                return false;

            var stats = game.CurrentGameStats;
            return stats == null || stats.EndTime <= stats.StartTime;
        }

        private static HashSet<uint> GetHearthstonePids()
        {
            var processes = Process.GetProcessesByName("Hearthstone");
            try
            {
                return new HashSet<uint>(processes.Select(process => (uint)process.Id));
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }

        private static async Task<ProbeResult> MeasureTcpConnectAsync(string address, ushort port, CancellationToken token)
        {
            if (token.IsCancellationRequested)
                return ProbeResult.InternalError("cancelled");

            var host = address.Trim('[', ']');
            IPAddress ip;
            if (!IPAddress.TryParse(host, out ip))
                return ProbeResult.InternalError("invalid address");
            if (ip.IsIPv4MappedToIPv6)
                ip = ip.MapToIPv4();
            if (ip.AddressFamily != AddressFamily.InterNetwork)
                return ProbeResult.InternalError("IPv4 required");

            using (var client = new TcpClient(AddressFamily.InterNetwork))
            using (token.Register(client.Close))
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                try
                {
                    var started = Stopwatch.GetTimestamp();
                    long completedAt = 0;
                    var rawConnectTask = client.ConnectAsync(ip, port);
                    var connectTask = rawConnectTask.ContinueWith(
                        task =>
                        {
                            completedAt = Stopwatch.GetTimestamp();
                            task.GetAwaiter().GetResult();
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                    var timeoutTask = Task.Delay(TimeoutMilliseconds, cts.Token);
                    var completed = await Task.WhenAny(connectTask, timeoutTask).ConfigureAwait(false);
                    if (token.IsCancellationRequested)
                    {
                        client.Close();
                        ObserveFault(connectTask);
                        return ProbeResult.InternalError("cancelled");
                    }

                    if (completed != connectTask)
                    {
                        client.Close();
                        ObserveFault(connectTask);
                        return ProbeResult.NetworkFailure("timeout");
                    }

                    cts.Cancel();
                    await connectTask.ConfigureAwait(false);
                    var remoteEndPoint = client.Client.RemoteEndPoint as IPEndPoint;
                    var remoteAddress = remoteEndPoint?.Address;
                    if (remoteAddress != null && remoteAddress.IsIPv4MappedToIPv6)
                        remoteAddress = remoteAddress.MapToIPv4();
                    if (remoteAddress != null && remoteAddress.AddressFamily != AddressFamily.InterNetwork)
                        remoteAddress = null;
                    var elapsedMilliseconds = Math.Max(
                        0,
                        (long)Math.Round(
                            (completedAt - started) * 1000.0 / Stopwatch.Frequency,
                            MidpointRounding.AwayFromZero));
                    return ProbeResult.Ok(elapsedMilliseconds, remoteAddress?.ToString());
                }
                catch (SocketException ex)
                {
                    return token.IsCancellationRequested
                        ? ProbeResult.InternalError("cancelled")
                        : ProbeResult.NetworkFailure(SocketStatus.Format(ex.SocketErrorCode));
                }
                catch
                {
                    return token.IsCancellationRequested
                        ? ProbeResult.InternalError("cancelled")
                        : ProbeResult.InternalError("error");
                }
            }
        }

        private static TimeSpan GetTimerInterval(ShowPingSettings settings)
        {
            return TimeSpan.FromSeconds(settings.CheckIntervalSeconds);
        }

        private void ResetHistoryIfEndpointChanged(string address, ushort port)
        {
            var endpointKey = address + ":" + port;
            lock (sync)
            {
                if (endpointKey == lastEndpointKey)
                    return;

                lastEndpointKey = endpointKey;
                pingHistory.Clear();
            }
        }

        private void InvalidateFallbackEndpointIfMatches(Endpoint endpoint)
        {
            lock (sync)
            {
                if (cachedFallbackEndpoint == null || endpoint == null ||
                    cachedFallbackEndpoint.Port != endpoint.Port ||
                    !string.Equals(cachedFallbackEndpoint.Address, endpoint.Address, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                cachedFallbackEndpoint = null;
                nextFallbackRefreshUtc = DateTime.MinValue;
                fallbackLookupBlockedUntilUtc = DateTime.MinValue;
            }
        }

        private CancellationTokenSource TakeActiveRefreshCancellationLocked()
        {
            var previous = activeRefreshCancellation;
            activeRefreshCancellation = null;
            return previous;
        }

        private static void CancelIgnoringDisposed(CancellationTokenSource cancellation)
        {
            if (cancellation == null)
                return;

            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private void ClearFallbackEndpointLocked()
        {
            var lookup = fallbackLookupTask;
            fallbackLookupTask = null;
            if (lookup != null)
                ObserveFault(lookup);

            cachedFallbackEndpoint = null;
            nextFallbackRefreshUtc = DateTime.MinValue;
            fallbackLookupBlockedUntilUtc = DateTime.MinValue;
        }

        private static void ObserveFault(Task task)
        {
            _ = task.ContinueWith(
                completed => { var ignored = completed.Exception; },
                TaskContinuationOptions.OnlyOnFaulted);
        }

        private void LogHdtEndpointErrorThrottled(string message)
        {
            if (TryReserveLogSlot(ref nextHdtEndpointErrorLogUtc))
                Log.Info("ShowPing HDT server info unavailable: " + message);
        }

        private void LogCheckErrorThrottled(string message)
        {
            if (TryReserveLogSlot(ref nextCheckErrorLogUtc))
                Log.Error(message);
        }

        private bool TryReserveLogSlot(ref DateTime nextLogUtc)
        {
            lock (logSync)
            {
                var now = DateTime.UtcNow;
                if (now < nextLogUtc)
                    return false;

                nextLogUtc = now.Add(ErrorLogInterval);
                return true;
            }
        }

        private void RecordPingResult(bool success)
        {
            lock (sync)
            {
                pingHistory.Enqueue(success);
                while (pingHistory.Count > PacketLossSampleSize)
                    pingHistory.Dequeue();
            }
        }

        private int GetFailurePercent()
        {
            return Math.Max(0, GetRecordedFailurePercent());
        }

        private int GetRecordedFailurePercent()
        {
            lock (sync)
            {
                if (pingHistory.Count == 0)
                    return -1;

                var failed = 0;
                foreach (var success in pingHistory)
                {
                    if (!success)
                        failed++;
                }

                return (int)Math.Round((failed * 100.0) / pingHistory.Count);
            }
        }

        private void Publish(NetworkSnapshot snapshot)
        {
            SnapshotChanged?.Invoke(snapshot);
        }
    }

    internal sealed class NetworkSnapshot
    {
        public static readonly NetworkSnapshot Empty = new NetworkSnapshot("--", "--", -1, Brushes.Gray, null, null, false, null);
        private NetworkSnapshot(
            string pingValue,
            string lossValue,
            int failurePercent,
            Brush brush,
            string endpoint,
            string endpointIp,
            bool hasMeasurement,
            string status)
        {
            PingValue = pingValue;
            LossValue = lossValue;
            FailurePercent = failurePercent;
            Brush = brush;
            Endpoint = endpoint;
            EndpointIp = endpointIp;
            HasMeasurement = hasMeasurement;
            Status = status;
        }

        public string PingValue { get; }
        public string LossValue { get; }
        public int FailurePercent { get; }
        public Brush Brush { get; }
        public string Endpoint { get; }
        public string EndpointIp { get; }
        public bool HasMeasurement { get; }
        public string Status { get; }

        public string PingText => "PING: " + PingValue;
        public string LossText => "CHECK FAIL: " + LossValue;

        public static NetworkSnapshot Success(long milliseconds, int failedPercent, string address, ushort port, string endpointIp)
        {
            return new NetworkSnapshot(
                FormatPingValue(milliseconds),
                failedPercent + "%",
                failedPercent,
                GetPingBrush(milliseconds),
                FormatEndpoint(address, port),
                FormatEndpoint(endpointIp, port),
                true,
                null);
        }

        private static string FormatPingValue(long milliseconds)
        {
            return Math.Min(milliseconds, 999) + " ms";
        }

        public static NetworkSnapshot AddressOnly(Endpoint endpoint)
        {
            var address = FormatEndpoint(endpoint.Address, endpoint.Port);
            return new NetworkSnapshot("--", "--", -1, Brushes.White, address, address, false, null);
        }

        public static NetworkSnapshot NoTarget(string reason, int failedPercent = -1)
        {
            var lossValue = failedPercent < 0 ? "--" : failedPercent + "%";
            return new NetworkSnapshot("\u2014", lossValue, failedPercent, Brushes.Gray, null, null, false, reason);
        }

        public static NetworkSnapshot Unavailable(string status, int failedPercent, string address, ushort port, string endpointIp)
        {
            var lossValue = failedPercent < 0 ? "--" : failedPercent + "%";
            return new NetworkSnapshot(
                "\u2014",
                lossValue,
                failedPercent,
                Brushes.Red,
                FormatEndpoint(address, port),
                FormatEndpoint(endpointIp, port),
                false,
                status);
        }

        private static Brush GetPingBrush(long milliseconds)
        {
            if (milliseconds >= 300)
                return Brushes.Red;
            if (milliseconds >= 100)
                return Brushes.Goldenrod;
            return Brushes.ForestGreen;
        }

        private static string FormatEndpoint(string address, ushort port)
        {
            if (string.IsNullOrWhiteSpace(address))
                return null;
            return port > 0 ? address + ":" + port : address;
        }
    }

    internal sealed class ProbeResult
    {
        private ProbeResult(bool success, long milliseconds, string status, bool countAsNetworkFailure, string remoteAddress)
        {
            Success = success;
            Milliseconds = milliseconds;
            Status = status;
            CountAsNetworkFailure = countAsNetworkFailure;
            RemoteAddress = remoteAddress;
        }

        public bool Success { get; }
        public long Milliseconds { get; }
        public string Status { get; }
        public bool CountAsNetworkFailure { get; }
        public string RemoteAddress { get; }

        public static ProbeResult Ok(long milliseconds, string remoteAddress)
        {
            return new ProbeResult(true, milliseconds, null, false, remoteAddress);
        }

        public static ProbeResult NetworkFailure(string status)
        {
            return new ProbeResult(false, 0, status, true, null);
        }

        public static ProbeResult InternalError(string status)
        {
            return new ProbeResult(false, 0, status, false, null);
        }
    }

    internal static class SocketStatus
    {
        public static string Format(SocketError error)
        {
            switch (error)
            {
                case SocketError.ConnectionRefused:
                    return "refused";
                case SocketError.ConnectionReset:
                    return "reset";
                case SocketError.HostUnreachable:
                case SocketError.NetworkUnreachable:
                    return "unreachable";
                case SocketError.TimedOut:
                    return "timeout";
                default:
                    return "socket error";
            }
        }
    }

    internal sealed class Endpoint
    {
        public Endpoint(string address, ushort port)
        {
            Address = address;
            Port = port;
        }

        public string Address { get; }
        public ushort Port { get; }
    }
}
