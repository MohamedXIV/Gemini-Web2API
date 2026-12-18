using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Domain.Server;

namespace GeminiWeb2API.Infrastructure.Runtime;

/// <summary>
/// Starts and force-stops only a Go server process whose identity can be proven.
/// The upstream v4.37.0 server has no graceful shutdown path, so stop is explicit
/// and intentionally named ForceStopOwnedProcessAsync.
/// </summary>
public sealed class GoServerProcessManager : IServerProcessManager, IDisposable
{
    private static readonly TimeSpan MaximumStartupTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ForceStopTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan HealthPollInterval = TimeSpan.FromMilliseconds(300);

    private readonly IServerStatusProvider _statusProvider;
    private readonly OwnershipStore _ownershipStore;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private Process? _liveProcess;
    private ProcessOwnershipRecord? _liveRecord;
    private bool _disposed;

    public GoServerProcessManager(
        IServerStatusProvider statusProvider,
        string ownershipFilePath)
    {
        _statusProvider = statusProvider ?? throw new ArgumentNullException(nameof(statusProvider));
        _ownershipStore = new OwnershipStore(ownershipFilePath);
    }

    public async Task<ServerStatusSnapshot> GetCurrentSnapshotAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var ownership = FindOwnedProcess();
            var endpointStatus = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
                .ConfigureAwait(false);

            if (ownership.State == OwnershipState.Unverifiable)
            {
                return endpointStatus with
                {
                    State = ServerState.Unknown,
                    Summary = "A previous process-ownership record exists, but its identity cannot be verified. The app will not start or stop another process."
                };
            }

            if (ownership.Process is null || ownership.Record is null)
            {
                return endpointStatus;
            }

            var processId = ownership.Process.Id;

            if (endpointStatus.State == ServerState.ExternalRunning)
            {
                return endpointStatus with
                {
                    State = ServerState.Running,
                    ProcessId = processId,
                    Summary = $"The desktop-owned Go server is healthy (PID {processId})."
                };
            }

            return endpointStatus with
            {
                State = ServerState.Faulted,
                ProcessId = processId,
                Summary = $"The desktop-owned process (PID {processId}) is still running, but its health endpoint is not healthy: {endpointStatus.Summary}"
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ServerStatusSnapshot> StartAsync(
        GoServerLaunchOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var ownership = FindOwnedProcess();
            var currentStatus = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
                .ConfigureAwait(false);

            if (ownership.State == OwnershipState.Unverifiable)
            {
                return currentStatus with
                {
                    State = ServerState.Unknown,
                    Summary = "The previous process identity could not be verified. Start was refused to avoid creating a duplicate server."
                };
            }

            if (ownership.Process is not null)
            {
                return currentStatus with
                {
                    State = currentStatus.State == ServerState.ExternalRunning
                        ? ServerState.Running
                        : ServerState.Faulted,
                    ProcessId = ownership.Process.Id,
                    Summary = "A process already owned by this desktop app exists; another instance was not started."
                };
            }

            if (currentStatus.State != ServerState.Stopped)
            {
                return currentStatus with
                {
                    Summary = $"Start skipped: the configured endpoint is not confirmed stopped. {currentStatus.Summary}"
                };
            }

            if (!TryValidateOptions(options, out var executablePath, out var configPath, out var workingDirectory, out var validationError))
            {
                return new ServerStatusSnapshot(
                    ServerState.Faulted,
                    validationError,
                    currentStatus.Endpoint);
            }

            var startupInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            // The config path is not a secret. Never pass admin/API keys or cookies as arguments.
            startupInfo.ArgumentList.Add("--config");
            startupInfo.ArgumentList.Add(configPath);

            var process = new Process { StartInfo = startupInfo };
            var listeningBanner = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            // v4.37.0 prints this only after net.Listen succeeds. Drain both streams so
            // the child cannot block on a full pipe; do not persist raw output.
            process.OutputDataReceived += (_, eventArgs) =>
            {
                if (eventArgs.Data?.Contains("Listening:", StringComparison.OrdinalIgnoreCase) == true)
                {
                    listeningBanner.TrySetResult(true);
                }
            };
            process.ErrorDataReceived += (_, _) => { };

            try
            {
                if (!process.Start())
                {
                    process.Dispose();
                    return new ServerStatusSnapshot(
                        ServerState.Faulted,
                        "Windows did not start the Go server process.",
                        currentStatus.Endpoint);
                }
            }
            catch (Exception exception) when (
                exception is Win32Exception or InvalidOperationException or IOException)
            {
                process.Dispose();
                return new ServerStatusSnapshot(
                    ServerState.Faulted,
                    $"The Go server process could not be started: {exception.Message}",
                    currentStatus.Endpoint);
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            ProcessOwnershipRecord record;

            try
            {
                record = new ProcessOwnershipRecord(
                    process.Id,
                    process.StartTime.ToUniversalTime().ToFileTimeUtc(),
                    executablePath);

                _liveProcess = process;
                _liveRecord = record;

                try
                {
                    _ownershipStore.Save(record);
                }
                catch (Exception exception) when (
                    exception is IOException or UnauthorizedAccessException)
                {
                    // The in-memory process handle remains verifiable for this app session.
                    // After restart, the child will be treated as external unless ownership
                    // metadata could be persisted.
                }
            }
            catch (Exception exception) when (
                exception is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // Without a verifiable start-time identity we cannot safely offer termination.
                process.Dispose();
                return new ServerStatusSnapshot(
                    ServerState.Faulted,
                    "The process started, but Windows did not expose enough identity information to manage it safely. It has been left running.",
                    currentStatus.Endpoint);
            }

            var deadline = DateTimeOffset.UtcNow.Add(options.StartupTimeout);

            while (DateTimeOffset.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (HasExited(process))
                {
                    var exitCode = TryGetExitCode(process);
                    ClearOwnedProcess();
                    var afterExit = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
                        .ConfigureAwait(false);

                    if (afterExit.State == ServerState.ExternalRunning)
                    {
                        return afterExit with
                        {
                            Summary = "The launched process exited before becoming ready; a different external Gemini Web2API server is reachable and was left untouched."
                        };
                    }

                    return new ServerStatusSnapshot(
                        ServerState.Faulted,
                        $"The Go server process exited before becoming healthy (exit code {exitCode}).",
                        currentStatus.Endpoint);
                }

                var latest = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
                    .ConfigureAwait(false);

                if (latest.State == ServerState.ExternalRunning &&
                    listeningBanner.Task.IsCompletedSuccessfully)
                {
                    return latest with
                    {
                        State = ServerState.Running,
                        ProcessId = process.Id,
                        Summary = $"The desktop-owned Go server is healthy (PID {process.Id})."
                    };
                }

                if (latest.State == ServerState.PortConflict)
                {
                    return latest with
                    {
                        ProcessId = process.Id,
                        Summary = $"A port conflict was detected while the desktop-owned process (PID {process.Id}) was starting. The process was not terminated automatically. {latest.Summary}"
                    };
                }

                await Task.Delay(HealthPollInterval, cancellationToken).ConfigureAwait(false);
            }

            return new ServerStatusSnapshot(
                ServerState.Starting,
                $"The Go process is running (PID {process.Id}), but the v4.37.0 Listening banner and a healthy GET / response were not both confirmed within {options.StartupTimeout.TotalSeconds:0} seconds. It remains tracked; the app did not terminate it automatically.",
                currentStatus.Endpoint,
                process.Id);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && _liveRecord is not null)
        {
            return new ServerStatusSnapshot(
                ServerState.Starting,
                $"Startup monitoring was cancelled. The owned process (PID {_liveRecord.ProcessId}) was left running and remains tracked.",
                ProcessId: _liveRecord.ProcessId);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ServerStatusSnapshot> ForceStopOwnedProcessAsync(
        bool userConfirmedForceStop,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var ownership = FindOwnedProcess();

            if (ownership.State == OwnershipState.Unverifiable)
            {
                var current = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
                    .ConfigureAwait(false);
                return current with
                {
                    State = ServerState.Unknown,
                    Summary = "The app could not prove ownership of the previous process. No process was stopped."
                };
            }

            if (ownership.Process is null || ownership.Record is null)
            {
                var external = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
                    .ConfigureAwait(false);

                return external.State == ServerState.ExternalRunning
                    ? external with
                    {
                        Summary = "This server is external to the desktop app. It can be used, but the app will not stop it."
                    }
                    : external;
            }

            if (!userConfirmedForceStop)
            {
                var status = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
                    .ConfigureAwait(false);

                return status with
                {
                    State = ServerState.Running,
                    ProcessId = ownership.Process.Id,
                    Summary = "No stop was performed. The v4.37.0 server has no graceful shutdown path; force-stop requires explicit user confirmation because active requests may be interrupted."
                };
            }

            var process = ownership.Process;

            // Revalidate the full identity immediately before termination.
            var identity = ValidateIdentity(process, ownership.Record);
            if (identity != IdentityState.Valid || HasExited(process))
            {
                return new ServerStatusSnapshot(
                    ServerState.Unknown,
                    "Process identity changed or could no longer be verified. The app refused to terminate it.");
            }

            try
            {
                process.Kill();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(ForceStopTimeout);
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new ServerStatusSnapshot(
                    ServerState.Faulted,
                    $"The force-stop request timed out for owned process PID {process.Id}. Ownership metadata was retained.");
            }
            catch (Exception exception) when (
                exception is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                return new ServerStatusSnapshot(
                    ServerState.Faulted,
                    $"Windows could not stop the owned process: {exception.Message}",
                    ProcessId: process.Id);
            }

            ClearOwnedProcess();

            var stopped = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
                .ConfigureAwait(false);

            return stopped with
            {
                State = ServerState.Stopped,
                ProcessId = null,
                Summary = "The desktop-owned Go server process was force-stopped. Any in-flight requests may have been interrupted."
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    private OwnershipLookup FindOwnedProcess()
    {
        if (_liveProcess is not null && _liveRecord is not null)
        {
            var liveIdentity = ValidateIdentity(_liveProcess, _liveRecord);
            if (liveIdentity == IdentityState.Valid)
            {
                return new OwnershipLookup(OwnershipState.Owned, _liveProcess, _liveRecord);
            }

            if (liveIdentity == IdentityState.Unverifiable)
            {
                return new OwnershipLookup(OwnershipState.Unverifiable, null, _liveRecord);
            }

            ClearOwnedProcess();
        }

        var stored = _ownershipStore.Load();
        if (stored.State == OwnershipLoadState.Unverifiable)
        {
            return new OwnershipLookup(OwnershipState.Unverifiable, null, null);
        }

        if (stored.Record is null)
        {
            return new OwnershipLookup(OwnershipState.None, null, null);
        }

        Process process;

        try
        {
            process = Process.GetProcessById(stored.Record.ProcessId);
        }
        catch (ArgumentException)
        {
            _ownershipStore.Clear();
            return new OwnershipLookup(OwnershipState.None, null, null);
        }
        catch (Exception exception) when (
            exception is Win32Exception or InvalidOperationException)
        {
            return new OwnershipLookup(OwnershipState.Unverifiable, null, stored.Record);
        }

        var identity = ValidateIdentity(process, stored.Record);

        if (identity == IdentityState.Valid)
        {
            _liveProcess = process;
            _liveRecord = stored.Record;
            return new OwnershipLookup(OwnershipState.Owned, process, stored.Record);
        }

        process.Dispose();

        if (identity == IdentityState.Stale)
        {
            _ownershipStore.Clear();
            return new OwnershipLookup(OwnershipState.None, null, null);
        }

        return new OwnershipLookup(OwnershipState.Unverifiable, null, stored.Record);
    }

    private static IdentityState ValidateIdentity(
        Process process,
        ProcessOwnershipRecord record)
    {
        try
        {
            if (process.HasExited)
            {
                return IdentityState.Stale;
            }

            var actualPath = process.MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(actualPath))
            {
                return IdentityState.Unverifiable;
            }

            var comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            var actualFullPath = Path.GetFullPath(actualPath);
            if (!string.Equals(actualFullPath, record.ExecutablePath, comparison))
            {
                return IdentityState.Stale;
            }

            var actualStartTime = process.StartTime.ToUniversalTime().ToFileTimeUtc();
            return actualStartTime == record.StartTimeUtcFileTime
                ? IdentityState.Valid
                : IdentityState.Stale;
        }
        catch (Exception exception) when (
            exception is Win32Exception or InvalidOperationException or NotSupportedException or IOException)
        {
            return IdentityState.Unverifiable;
        }
    }

    private static bool TryValidateOptions(
        GoServerLaunchOptions options,
        out string executablePath,
        out string configPath,
        out string workingDirectory,
        out string error)
    {
        executablePath = string.Empty;
        configPath = string.Empty;
        workingDirectory = string.Empty;
        error = string.Empty;

        if (options.StartupTimeout <= TimeSpan.Zero ||
            options.StartupTimeout > MaximumStartupTimeout)
        {
            error = $"Startup timeout must be greater than zero and no more than {MaximumStartupTimeout.TotalMinutes:0} minutes.";
            return false;
        }

        try
        {
            executablePath = Path.GetFullPath(options.ExecutablePath);
            configPath = Path.GetFullPath(options.ConfigurationPath);
            workingDirectory = Path.GetFullPath(options.WorkingDirectory);
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = $"One of the configured launch paths is invalid: {exception.Message}";
            return false;
        }

        if (!File.Exists(executablePath))
        {
            error = $"Go server executable was not found: {executablePath}";
            return false;
        }

        if (!File.Exists(configPath))
        {
            error = $"Go server config file was not found: {configPath}";
            return false;
        }

        if (!Directory.Exists(workingDirectory))
        {
            error = $"Go server working directory was not found: {workingDirectory}";
            return false;
        }

        return true;
    }

    private static bool HasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static int? TryGetExitCode(Process process)
    {
        try
        {
            return process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private void ClearOwnedProcess()
    {
        _ownershipStore.Clear();
        _liveRecord = null;
        _liveProcess?.Dispose();
        _liveProcess = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _liveProcess?.Dispose();
        _gate.Dispose();
        _disposed = true;
    }

    private enum IdentityState
    {
        Valid,
        Stale,
        Unverifiable
    }

    private enum OwnershipState
    {
        None,
        Owned,
        Unverifiable
    }

    private enum OwnershipLoadState
    {
        None,
        Found,
        Unverifiable
    }

    private sealed record ProcessOwnershipRecord(
        int ProcessId,
        long StartTimeUtcFileTime,
        string ExecutablePath);

    private sealed record OwnershipLookup(
        OwnershipState State,
        Process? Process,
        ProcessOwnershipRecord? Record);

    private sealed record OwnershipLoadResult(
        OwnershipLoadState State,
        ProcessOwnershipRecord? Record);

    private sealed class OwnershipStore(string filePath)
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        public OwnershipLoadResult Load()
        {
            if (!File.Exists(filePath))
            {
                return new OwnershipLoadResult(OwnershipLoadState.None, null);
            }

            try
            {
                var json = File.ReadAllText(filePath);
                var record = JsonSerializer.Deserialize<ProcessOwnershipRecord>(json);

                return record is null
                    ? new OwnershipLoadResult(OwnershipLoadState.Unverifiable, null)
                    : new OwnershipLoadResult(OwnershipLoadState.Found, record);
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or JsonException)
            {
                return new OwnershipLoadResult(OwnershipLoadState.Unverifiable, null);
            }
        }

        public void Save(ProcessOwnershipRecord record)
        {
            var directory = Path.GetDirectoryName(filePath)
                ?? throw new IOException("The process-ownership directory is invalid.");

            Directory.CreateDirectory(directory);

            var temporaryPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(record, JsonOptions));
                File.Move(temporaryPath, filePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        public void Clear()
        {
            try
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
            catch (IOException)
            {
                // A stale owner record is safe: its full process identity is checked on next load.
            }
            catch (UnauthorizedAccessException)
            {
                // Never trade process safety for an inability to remove metadata.
            }
        }
    }
}
