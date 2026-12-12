using HoverPocket.Shell.Configuration;
using System.IO;
using System.Media;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HoverPocket.Shell.Providers.Timer;

internal sealed class TimerStore : IDisposable
{
    public const int MaxConcurrentStopwatches = 4;
    public const int MaxConcurrentTimers = 4;
    public const int MaxPinnedPresets = 4;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly object _gate = new();
    private readonly ITimerClock _clock;
    private readonly ITimerAlertSound _alertSound;
    private readonly bool _enableScheduler;
    private System.Threading.Timer? _tickTimer;
    private bool _disposed;
    private bool _expirySavePending;
    private readonly List<TimerAlert> _waitingAlerts = [];
    private readonly HashSet<string> _preserveFiles = [];

    public TimerStore(
        string? storageDirectory = null,
        ITimerClock? clock = null,
        ITimerAlertSound? alertSound = null,
        bool enableScheduler = true)
    {
        StorageDirectory = storageDirectory ?? DefaultStorageDirectory();
        _clock = clock ?? SystemTimerClock.Instance;
        _alertSound = alertSound ?? new SystemTimerAlertSound();
        _enableScheduler = enableScheduler;

        var drafts = LoadOrDefault(DraftsPath, DraftsSnapshot.Default());
        DraftStopwatch = drafts.Stopwatch ?? StopwatchPreset.DefaultDraft();
        if (drafts.Timer is null || drafts.Pomodoro is null) _preserveFiles.Add(DraftsPath);
        DraftTimer = drafts.Timer ?? TimerPreset.DefaultTimerDraft();
        DraftPomodoro = drafts.Pomodoro ?? TimerPreset.DefaultPomodoroDraft();
        PinnedPresets = ReadEntries<TimerPreset>(PinnedPath)
            .Take(MaxPinnedPresets)
            .ToList();
        RunningTimers = RestoreRunningTimers();
        RunningStopwatches = [];
        SyncTickTimer();
    }

    public event EventHandler<TimerAlert>? AlertFired;

    public string StorageDirectory { get; }

    public TimerPreset DraftTimer { get; private set; }

    public TimerPreset DraftPomodoro { get; private set; }

    public StopwatchPreset DraftStopwatch { get; private set; }

    public List<TimerPreset> PinnedPresets { get; private set; }

    public List<RunningTimer> RunningTimers { get; private set; }

    public List<RunningStopwatch> RunningStopwatches { get; private set; }

    public TimerAlert? ActiveAlert { get; private set; }

    private string DraftsPath => Path.Combine(StorageDirectory, "drafts.json");

    private string PinnedPath => Path.Combine(StorageDirectory, "pinned.json");

    private string RunningPath => Path.Combine(StorageDirectory, "running.json");

    public TimerSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public RunningTimer? GetRunningTimer(Guid id)
    {
        lock (_gate)
        {
            return RunningTimers.FirstOrDefault(timer => timer.Id == id);
        }
    }

    public TimerSnapshot UpdateDraftTimer(TimerPreset preset)
    {
        lock (_gate)
        {
            DraftTimer = preset with { IsPomodoro = false };
            PersistDraftsLocked();
            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot UpdateDraftStopwatch(StopwatchPreset preset)
    {
        lock (_gate)
        {
            DraftStopwatch = preset;
            PersistDraftsLocked();
            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot UpdateDraftPomodoro(TimerPreset preset)
    {
        lock (_gate)
        {
            DraftPomodoro = preset with { IsPomodoro = true };
            PersistDraftsLocked();
            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot Start(TimerPreset preset, Guid? pinnedPresetId = null)
    {
        lock (_gate)
        {
            if (RunningTimers.Count >= MaxConcurrentTimers)
            {
                return BuildSnapshotLocked(_clock.UtcNow);
            }

            var phaseDuration = ClampDuration(preset.IsPomodoro ? preset.WorkDurationSeconds : preset.DurationSeconds);
            if (phaseDuration <= 0)
            {
                return BuildSnapshotLocked(_clock.UtcNow);
            }

            var now = _clock.UtcNow;
            var created = new RunningTimer(
                Guid.NewGuid(),
                preset.Title,
                preset.Color,
                preset.SoundEnabled,
                preset.IsPomodoro,
                PomodoroPhase.Work,
                0,
                now.AddSeconds(phaseDuration),
                phaseDuration,
                PausedRemainingSeconds: null,
                WorkDurationSeconds: ClampDuration(preset.WorkDurationSeconds),
                RestDurationSeconds: ClampDuration(preset.RestDurationSeconds),
                pinnedPresetId);
            RunningTimers.Add(created);
            try
            {
                PersistRunningLocked();
            }
            catch
            {
                RunningTimers.RemoveAll(timer => timer.Id == created.Id);
                throw;
            }
            SyncTickTimerLocked();
            return BuildSnapshotLocked(now);
        }
    }

    public TimerSnapshot Pause(Guid id)
    {
        lock (_gate)
        {
            var index = RunningTimers.FindIndex(timer => timer.Id == id);
            if (index >= 0 && !RunningTimers[index].IsPaused)
            {
                var timer = RunningTimers[index];
                RunningTimers[index] = timer with { PausedRemainingSeconds = timer.RemainingSeconds(_clock.UtcNow) };
                try
                {
                    PersistRunningLocked();
                }
                catch
                {
                    RunningTimers[index] = timer;
                    throw;
                }
                SyncTickTimerLocked();
            }

            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot Resume(Guid id)
    {
        lock (_gate)
        {
            var index = RunningTimers.FindIndex(timer => timer.Id == id);
            if (index >= 0 && RunningTimers[index].PausedRemainingSeconds is { } remaining)
            {
                var timer = RunningTimers[index];
                RunningTimers[index] = timer with
                {
                    PausedRemainingSeconds = null,
                    EndAtUtc = _clock.UtcNow.AddSeconds(remaining)
                };
                try
                {
                    PersistRunningLocked();
                }
                catch
                {
                    RunningTimers[index] = timer;
                    throw;
                }
                SyncTickTimerLocked();
            }

            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot Stop(Guid id)
    {
        lock (_gate)
        {
            var index = RunningTimers.FindIndex(timer => timer.Id == id);
            if (index < 0)
            {
                _waitingAlerts.RemoveAll(alert => alert.Id == id);
                if (ActiveAlert?.Id == id)
                {
                    StopAlertLocked();
                }
                return BuildSnapshotLocked(_clock.UtcNow);
            }
            var timer = RunningTimers[index];
            RunningTimers.RemoveAt(index);
            try
            {
                PersistRunningLocked();
            }
            catch
            {
                RunningTimers.Insert(index, timer);
                throw;
            }
            _waitingAlerts.RemoveAll(alert => alert.Id == id);
            if (ActiveAlert?.Id == id)
            {
                StopAlertLocked();
            }
            SyncTickTimerLocked();
            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot StopAlert()
    {
        lock (_gate)
        {
            StopAlertLocked();
            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot StartStopwatch(StopwatchPreset? preset = null)
    {
        lock (_gate)
        {
            var now = _clock.UtcNow;
            if (RunningStopwatches.Count < MaxConcurrentStopwatches)
            {
                var selected = preset ?? DraftStopwatch;
                RunningStopwatches.Add(new RunningStopwatch(
                    Guid.NewGuid(),
                    selected.Title,
                    selected.Color,
                    AccumulatedSeconds: 0,
                    StartedAtUtc: now));
            }

            return BuildSnapshotLocked(now);
        }
    }

    public TimerSnapshot PauseStopwatch(Guid id)
    {
        lock (_gate)
        {
            var now = _clock.UtcNow;
            var index = RunningStopwatches.FindIndex(stopwatch => stopwatch.Id == id);
            if (index >= 0 && RunningStopwatches[index].IsRunning)
            {
                var stopwatch = RunningStopwatches[index];
                RunningStopwatches[index] = stopwatch with
                {
                    AccumulatedSeconds = stopwatch.ElapsedSeconds(now),
                    StartedAtUtc = null
                };
            }

            return BuildSnapshotLocked(now);
        }
    }

    public TimerSnapshot ResumeStopwatch(Guid id)
    {
        lock (_gate)
        {
            var now = _clock.UtcNow;
            var index = RunningStopwatches.FindIndex(stopwatch => stopwatch.Id == id);
            if (index >= 0 && !RunningStopwatches[index].IsRunning)
            {
                RunningStopwatches[index] = RunningStopwatches[index] with { StartedAtUtc = now };
            }

            return BuildSnapshotLocked(now);
        }
    }

    public TimerSnapshot StopStopwatch(Guid id)
    {
        lock (_gate)
        {
            RunningStopwatches.RemoveAll(stopwatch => stopwatch.Id == id);
            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot PinPreset(TimerPreset preset)
    {
        lock (_gate)
        {
            if (PinnedPresets.Count < MaxPinnedPresets)
            {
                PinnedPresets.Add(preset with { Id = Guid.NewGuid() });
                PersistPinnedLocked();
            }

            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot RemovePinnedPreset(Guid id)
    {
        lock (_gate)
        {
            PinnedPresets.RemoveAll(preset => preset.Id == id);
            for (var index = 0; index < RunningTimers.Count; index++)
            {
                if (RunningTimers[index].PinnedPresetId == id)
                {
                    RunningTimers[index] = RunningTimers[index] with { PinnedPresetId = null };
                }
            }

            PersistPinnedLocked();
            PersistRunningLocked();
            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot TogglePin(Guid timerId)
    {
        lock (_gate)
        {
            var index = RunningTimers.FindIndex(timer => timer.Id == timerId);
            if (index < 0)
            {
                return BuildSnapshotLocked(_clock.UtcNow);
            }

            var timer = RunningTimers[index];
            if (timer.PinnedPresetId is { } pinnedPresetId)
            {
                return RemovePinnedPreset(pinnedPresetId);
            }

            if (PinnedPresets.Count >= MaxPinnedPresets)
            {
                return BuildSnapshotLocked(_clock.UtcNow);
            }

            var preset = new TimerPreset(
                Guid.NewGuid(),
                timer.Title,
                timer.IsPomodoro,
                timer.IsPomodoro ? timer.WorkDurationSeconds : timer.PhaseDurationSeconds,
                timer.WorkDurationSeconds,
                timer.RestDurationSeconds,
                timer.Color,
                timer.SoundEnabled);
            PinnedPresets.Add(preset);
            RunningTimers[index] = timer with { PinnedPresetId = preset.Id };
            PersistPinnedLocked();
            PersistRunningLocked();
            return BuildSnapshotLocked(_clock.UtcNow);
        }
    }

    public TimerSnapshot CheckExpired()
    {
        List<TimerAlert> firedAlerts = [];
        TimerSnapshot snapshot;
        lock (_gate)
        {
            var now = _clock.UtcNow;
            var expired = RunningTimers
                .Where(timer => !timer.IsPaused && timer.EndAtUtc <= now)
                .ToArray();

            foreach (var timer in expired)
            {
                var alert = FireLocked(timer, now);
                if (alert is not null)
                {
                    firedAlerts.Add(alert);
                }
            }

            if (expired.Length > 0 || _expirySavePending)
            {
                try
                {
                    PersistRunningLocked();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // The alerts and phase changes already happened. Retry only the current snapshot.
                    _expirySavePending = true;
                }
            }

            SyncTickTimerLocked();
            snapshot = BuildSnapshotLocked(now);
        }

        foreach (var alert in firedAlerts)
        {
            AlertFired?.Invoke(this, alert);
        }

        return snapshot;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _tickTimer?.Dispose();
        _alertSound.Dispose();
    }

    private TimerAlert? FireLocked(RunningTimer timer, DateTimeOffset now)
    {
        var index = RunningTimers.FindIndex(candidate => candidate.Id == timer.Id);
        if (index < 0)
        {
            return null;
        }

        var alert = new TimerAlert(timer.Id, timer.Title, timer.Color, now, timer.SoundEnabled);
        if (ActiveAlert is null)
        {
            ActiveAlert = alert;
            if (alert.SoundEnabled) _alertSound.StartLoop();
        }
        else if (ActiveAlert.Id != alert.Id && !_waitingAlerts.Any(item => item.Id == alert.Id))
        {
            // A repeating Pomodoro keeps advancing while its previous alert is still visible.
            _waitingAlerts.Add(alert);
        }

        if (timer.IsPomodoro)
        {
            var next = RunningTimers[index];
            next = next.Phase == PomodoroPhase.Work
                ? next with
                {
                    CompletedWorkCycles = next.CompletedWorkCycles + 1,
                    Phase = PomodoroPhase.Rest,
                    PhaseDurationSeconds = Math.Max(next.RestDurationSeconds, 1)
                }
                : next with
                {
                    Phase = PomodoroPhase.Work,
                    PhaseDurationSeconds = Math.Max(next.WorkDurationSeconds, 1)
                };
            RunningTimers[index] = next with { EndAtUtc = now.AddSeconds(next.PhaseDurationSeconds) };
        }
        else
        {
            RunningTimers.RemoveAt(index);
        }

        return alert;
    }

    private void StopAlertLocked()
    {
        _alertSound.Stop();
        ActiveAlert = _waitingAlerts.FirstOrDefault();
        if (ActiveAlert is null) return;
        _waitingAlerts.RemoveAt(0);
        if (ActiveAlert.SoundEnabled) _alertSound.StartLoop();
    }

    private List<RunningTimer> RestoreRunningTimers()
    {
        var decoded = ReadEntries<RunningTimer>(RunningPath);
        var now = _clock.UtcNow;
        var restored = decoded
            .Where(timer => timer.IsPaused || timer.EndAtUtc > now)
            .Take(MaxConcurrentTimers)
            .ToList();
        if (restored.Count != decoded.Length)
        {
            RunningTimers = restored;
            try { PersistRunningLocked(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _expirySavePending = true;
            }
        }

        return restored;
    }

    private TimerSnapshot BuildSnapshotLocked(DateTimeOffset now)
    {
        return new TimerSnapshot(
            DraftStopwatch,
            DraftTimer,
            DraftPomodoro,
            PinnedPresets.ToArray(),
            RunningStopwatches.Select(stopwatch => new RunningStopwatchSnapshot(
                stopwatch.Id,
                stopwatch.Title,
                stopwatch.Color,
                stopwatch.AccumulatedSeconds,
                stopwatch.StartedAtUtc,
                stopwatch.IsRunning,
                stopwatch.ElapsedSeconds(now))).ToArray(),
            RunningTimers.Select(timer => new RunningTimerSnapshot(
                timer.Id,
                timer.Title,
                timer.Color,
                timer.SoundEnabled,
                timer.IsPomodoro,
                timer.Phase,
                timer.CompletedWorkCycles,
                timer.EndAtUtc,
                timer.PhaseDurationSeconds,
                timer.PausedRemainingSeconds,
                timer.WorkDurationSeconds,
                timer.RestDurationSeconds,
                timer.PinnedPresetId,
                timer.IsPaused,
                timer.RemainingSeconds(now),
                timer.Progress(now))).ToArray(),
            ActiveAlert,
            RunningStopwatches.Count < MaxConcurrentStopwatches,
            RunningTimers.Count < MaxConcurrentTimers,
            PinnedPresets.Count < MaxPinnedPresets,
            now);
    }

    private void PersistDraftsLocked()
    {
        Persist(DraftsPath, new DraftsSnapshot(DraftStopwatch, DraftTimer, DraftPomodoro));
    }

    private void PersistPinnedLocked()
    {
        Persist(PinnedPath, PinnedPresets);
    }

    private void PersistRunningLocked()
    {
        Persist(RunningPath, RunningTimers);
        _expirySavePending = false;
    }

    private void Persist<T>(string path, T value)
    {
        Directory.CreateDirectory(StorageDirectory);
        var preserve = _preserveFiles.Contains(path);
        RecoverableJsonFile.Write(path, value, JsonOptions, ref preserve);
        _preserveFiles.Remove(path);
    }

    private T[] ReadEntries<T>(string path) where T : class
    {
        var entries = LoadOrDefault(path, Array.Empty<T>());
        if (!entries.Any(entry => entry is null)) return entries;
        _preserveFiles.Add(path);
        return entries.OfType<T>().ToArray();
    }

    private T LoadOrDefault<T>(string path, T fallback)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions) ?? throw new JsonException();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return fallback;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _preserveFiles.Add(path);
            return fallback;
        }
    }

    private void SyncTickTimer()
    {
        lock (_gate)
        {
            SyncTickTimerLocked();
        }
    }

    private void SyncTickTimerLocked()
    {
        if (!_enableScheduler || _disposed)
        {
            return;
        }

        var needsTick = _expirySavePending || RunningTimers.Any(timer => !timer.IsPaused);
        if (needsTick && _tickTimer is null)
        {
            _tickTimer = new System.Threading.Timer(_ => CheckExpired(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
            return;
        }

        if (!needsTick && _tickTimer is not null)
        {
            _tickTimer.Dispose();
            _tickTimer = null;
        }
    }

    private static double ClampDuration(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds))
        {
            return 0;
        }

        return Math.Clamp(seconds, 0, 24 * 60 * 60);
    }

    private static string DefaultStorageDirectory()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "HoverPocket", "timer");
    }

    private sealed record DraftsSnapshot(
        StopwatchPreset? Stopwatch,
        TimerPreset Timer,
        TimerPreset Pomodoro)
    {
        public static DraftsSnapshot Default()
        {
            return new DraftsSnapshot(
                StopwatchPreset.DefaultDraft(),
                TimerPreset.DefaultTimerDraft(),
                TimerPreset.DefaultPomodoroDraft());
        }
    }
}

internal interface ITimerClock
{
    DateTimeOffset UtcNow { get; }
}

internal sealed class SystemTimerClock : ITimerClock
{
    public static SystemTimerClock Instance { get; } = new();

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

internal sealed class ManualTimerClock(DateTimeOffset utcNow) : ITimerClock
{
    public DateTimeOffset UtcNow { get; private set; } = utcNow;

    public void Advance(TimeSpan duration)
    {
        UtcNow = UtcNow.Add(duration);
    }
}

internal interface ITimerAlertSound : IDisposable
{
    void StartLoop();

    void Stop();
}

internal sealed class SystemTimerAlertSound : ITimerAlertSound
{
    private System.Threading.Timer? _loopTimer;

    public void StartLoop()
    {
        Stop();
        Play(null);
        _loopTimer = new System.Threading.Timer(Play, null, TimeSpan.FromSeconds(1.2), TimeSpan.FromSeconds(1.2));
    }

    public void Stop()
    {
        _loopTimer?.Dispose();
        _loopTimer = null;
    }

    public void Dispose()
    {
        Stop();
    }

    private static void Play(object? state)
    {
        _ = state;
        SystemSounds.Exclamation.Play();
    }
}

internal sealed class NullTimerAlertSound : ITimerAlertSound
{
    public int StartCount { get; private set; }

    public int StopCount { get; private set; }

    public void StartLoop()
    {
        StartCount++;
    }

    public void Stop()
    {
        StopCount++;
    }

    public void Dispose()
    {
    }
}
