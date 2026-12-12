using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HoverPocket.Shell.Capabilities;
using HoverPocket.Shell.Services;

namespace HoverPocket.Shell.Providers.Calendar;

internal sealed class CalendarStore
{
    private readonly GoogleOAuthService _oauth;
    private readonly GoogleCalendarApiClient _apiClient;
    private readonly object _lock = new();
    private CalendarSnapshot? _snapshot;
    private CancellationTokenSource? _monthRequest;
    private readonly Dictionary<DateTimeOffset, CalendarSnapshot> _recentMonths = new();
    private int _connectionRevision;
    private DateTimeOffset _monthAnchor = new(DateTime.Today);
    private DateTimeOffset _selectedDate = new(DateTime.Today);
    private DateTimeOffset? _hoveredDate;
    private string _connectionStatus = "signed_out";
    private string _loadStatus = "idle";
    private string _message = string.Empty;

    public CalendarStore(GoogleOAuthService? oauth = null)
    {
        _oauth = oauth ?? new GoogleOAuthService();
        _apiClient = new GoogleCalendarApiClient(_oauth);
    }

    public CalendarProviderState BuildState()
    {
        lock (_lock)
        {
            RefreshConnectionStatus();
            var snapshot = _snapshot ?? EmptySnapshot(_monthAnchor);
            var selectedEvents = snapshot.EventsForDay(_selectedDate);
            return new CalendarProviderState(
                _connectionStatus,
                _loadStatus,
                ResolveMessage(),
                _monthAnchor,
                _selectedDate,
                _hoveredDate,
                snapshot.Sources,
                snapshot.DayCells(_monthAnchor, _selectedDate, _hoveredDate),
                selectedEvents,
                _snapshot?.UpdatedAt,
                SetupInstructions());
        }
    }

    public async Task<CalendarProviderState> SignInAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            ResetMonths();
            _connectionStatus = "signing_in";
            _message = "Google Calendar 認証を開始しています。";
        }

        try
        {
            await _oauth.SignInAsync(cancellationToken);
            lock (_lock)
            {
                _connectionStatus = "signed_in";
                _message = "Google Calendar に接続しました。";
            }

            return await LoadMonthAsync(_monthAnchor, cancellationToken);
        }
        catch (Exception ex) when (ex is GoogleOAuthException or InvalidOperationException or IOException)
        {
            lock (_lock)
            {
                _connectionStatus = ex is GoogleOAuthException { RequiresReconnect: true } ? "needs_reconnect" : "signed_out";
                _loadStatus = "failed";
                _message = SafeMessage(ex);
            }

            return BuildState();
        }
    }

    public CalendarProviderState SignOut()
    {
        try
        {
            _oauth.SignOut();
        }
        catch (InvalidOperationException ex)
        {
            lock (_lock)
            {
                _message = SafeMessage(ex);
            }
        }

        lock (_lock)
        {
            ResetMonths();
            _connectionStatus = "signed_out";
            _loadStatus = "idle";
            _message = "Google Calendar から切断しました。";
        }

        return BuildState();
    }

    private void ResetMonths()
    {
        _connectionRevision++;
        _monthRequest?.Cancel();
        _monthRequest = null;
        _snapshot = null;
        _recentMonths.Clear();
    }

    public async Task<CalendarProviderState> LoadMonthAsync(
        DateTimeOffset monthAnchor,
        CancellationToken cancellationToken = default,
        DateTimeOffset? selectedDate = null,
        bool allowCache = false)
    {
        var month = new DateTimeOffset(CalendarDateMath.StartOfMonth(monthAnchor.LocalDateTime));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CalendarSnapshot? cached;
        lock (_lock)
        {
            _monthRequest?.Cancel();
            _monthRequest = request;
            _monthAnchor = month;
            var selection = (selectedDate ?? _selectedDate).LocalDateTime.Date;
            _selectedDate = CalendarDateMath.StartOfMonth(selection) == month.LocalDateTime
                ? new DateTimeOffset(selection) : month;
            _hoveredDate = null;
            if (_snapshot?.MonthAnchor != month) _snapshot = _recentMonths.GetValueOrDefault(month);
            cached = _snapshot;
            _loadStatus = "loading";
            _message = "予定を取得しています。";
        }

        try
        {
            if (!_oauth.IsConfigured)
                throw new GoogleOAuthException("missing_configuration", "Google OAuth client is not configured.");
            var status = _oauth.StoredCredentialStatus();
            if (status != GoogleOAuthStoredCredentialStatus.Ready)
                throw status == GoogleOAuthStoredCredentialStatus.NeedsReconnect
                    ? new GoogleOAuthException("needs_reconnect", "Reconnect Google Calendar to continue.", requiresReconnect: true)
                    : new GoogleOAuthException("signed_out", "Google Calendar is not connected.", requiresReconnect: true);

            var snapshot = allowCache && cached != null &&
                DateTimeOffset.UtcNow - cached.UpdatedAt < TimeSpan.FromMinutes(1)
                ? cached
                : await _apiClient.FetchMonthAsync(month, request.Token);
            lock (_lock)
            {
                if (ReferenceEquals(_monthRequest, request))
                {
                    _snapshot = snapshot;
                    _recentMonths[month] = snapshot;
                    if (_recentMonths.Count > 3)
                    {
                        var oldest = _recentMonths.Where(item => item.Key != month).MinBy(item => item.Value.UpdatedAt);
                        _recentMonths.Remove(oldest.Key);
                    }
                    _connectionStatus = "signed_in";
                    _loadStatus = "loaded";
                    _message = "予定を取得しました。";
                }
            }
        }
        catch (Exception ex) when (ex is GoogleOAuthException or GoogleCalendarApiException or HttpRequestException or OperationCanceledException or InvalidOperationException)
        {
            lock (_lock)
            {
                if (ReferenceEquals(_monthRequest, request))
                {
                    SetFailure(ex);
                    if (_connectionStatus == "needs_reconnect") ResetMonths();
                }
            }
        }
        finally
        {
            lock (_lock)
                if (ReferenceEquals(_monthRequest, request)) _monthRequest = null;
        }

        return BuildState();
    }

    public void SelectDate(DateTimeOffset date)
    {
        lock (_lock)
        {
            var day = date.LocalDateTime.Date;
            if (CalendarDateMath.StartOfMonth(day) == CalendarDateMath.StartOfMonth(_monthAnchor.LocalDateTime))
                _selectedDate = new DateTimeOffset(day);
        }
    }

    public CalendarProviderState HoverDate(DateTimeOffset? date)
    {
        lock (_lock)
        {
            _hoveredDate = date is null ? null : new DateTimeOffset(date.Value.LocalDateTime.Date);
        }

        return BuildState();
    }

    public CalendarEventDraft? CreateDefaultDraft(DateTimeOffset day)
    {
        lock (_lock)
        {
            var source = WritableSources().FirstOrDefault(item => item.IsPrimary)
                ?? WritableSources().FirstOrDefault();
            if (source is null)
            {
                return null;
            }

            var localDay = day.LocalDateTime.Date;
            var start = new DateTimeOffset(localDay.AddHours(9));
            return new CalendarEventDraft(
                source.Id,
                null,
                string.Empty,
                null,
                null,
                start,
                start.AddHours(1),
                IsAllDay: false);
        }
    }

    public async Task<CalendarProviderState> CreateEventAsync(
        CalendarEventDraft draft,
        CancellationToken cancellationToken = default,
        Guid? requestId = null)
    {
        var normalized = draft.Normalized();
        try
        {
            EnsureWritableCalendar(normalized.CalendarId);
            var revision = _connectionRevision;
            var eventId = requestId is { } key ? CapabilityEventId(key.ToString("N")) : null;
            var source = WritableSources().FirstOrDefault(item => item.Id == normalized.CalendarId);
            try
            {
                await _apiClient.CreateEventAsync(normalized, cancellationToken, source, eventId);
            }
            catch (GoogleCalendarApiException ex) when (ex.Code == "conflict" && eventId != null && source != null)
            {
                var saved = await _apiClient.FetchEventAsync(source.Id, eventId, source, cancellationToken);
                if (!CapabilityEventMatches(saved, normalized))
                    throw new InvalidOperationException("同じ操作の予定が登録済みです。更新して内容を確認してください。");
            }
            return await AfterMutationAsync(revision, cancellationToken);
        }
        catch (Exception ex) when (ex is GoogleOAuthException or GoogleCalendarApiException or HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            SetFailure(ex);
            return BuildState();
        }
    }

    public async Task<IReadOnlyList<CalendarEventOccurrence>> ListEventsForCapabilityAsync(
        DateTimeOffset start,
        DateTimeOffset end,
        CancellationToken cancellationToken = default)
    {
        // The caller filters all-day events by local date. Include both timezone boundaries.
        var revision = ConnectedRevision();
        var result = await _apiClient.FetchWindowAsync(start, start.AddDays(-1), end.AddDays(1), cancellationToken);
        if (revision != ConnectedRevision()) throw new GoogleCalendarApiException("calendar_unavailable", "Calendar account changed.");
        return result.Events;
    }

    private int ConnectedRevision()
    {
        lock (_lock)
        {
            RefreshConnectionStatus();
            if (_connectionStatus != "signed_in")
                throw new GoogleCalendarApiException("calendar_unavailable", ResolveMessage());
            return _connectionRevision;
        }
    }

    public async Task<CalendarEventOccurrence?> GetEventForCapabilityAsync(
        string eventRef,
        CancellationToken cancellationToken = default)
    {
        CalendarSource? source;
        lock (_lock)
        {
            var cached = _snapshot?.Events.FirstOrDefault(item => item.Id == eventRef);
            if (cached is not null)
            {
                return cached;
            }
            var separator = eventRef.LastIndexOf(':');
            if (separator <= 0 || separator >= eventRef.Length - 1)
            {
                return null;
            }
            var calendarId = eventRef[..separator];
            source = _snapshot?.Sources.FirstOrDefault(item => item.Id == calendarId);
        }

        var split = eventRef.LastIndexOf(':');
        return await _apiClient.FetchEventAsync(
            eventRef[..split],
            eventRef[(split + 1)..],
            source,
            cancellationToken);
    }

    public async Task<CalendarEventOccurrence> CreateEventForCapabilityAsync(
        CalendarCapabilityCreateRequest request,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var externalEventId = CapabilityEventId(idempotencyKey);
        var revision = ConnectedRevision();
        var sources = await _apiClient.FetchSourcesAsync(cancellationToken);
        if (revision != ConnectedRevision()) throw new GoogleCalendarApiException("calendar_unavailable", "Calendar account changed.");
        var source = SelectWritableSourceForCapability(sources, request.CalendarId);

        var draft = new CalendarEventDraft(
            source.Id,
            null,
            request.Title,
            request.Location,
            request.Notes,
            request.Start,
            request.End,
            request.IsAllDay).Normalized();
        CalendarEventOccurrence created;
        try
        {
            created = await _apiClient.CreateEventAsync(draft, cancellationToken, source, externalEventId);
        }
        catch (GoogleCalendarApiException ex) when (ex.Code == "conflict")
        {
            created = await _apiClient.FetchEventAsync(source.Id, externalEventId, source, cancellationToken);
        }
        var observed = await _apiClient.FetchEventAsync(
            source.Id,
            created.GoogleEventId,
            source,
            cancellationToken);
        if (!CapabilityEventMatches(observed, draft))
        {
            throw new CapabilityHandlerException("CAPABILITY_READBACK_MISMATCH", "calendar.idempotency");
        }
        await AfterMutationAsync(revision, cancellationToken);
        return observed;
    }

    internal static bool CapabilityEventMatches(
        CalendarEventOccurrence observed,
        CalendarEventDraft draft)
    {
        var timeMatches = draft.IsAllDay
            ? observed.IsAllDay
                && observed.AllDayStart == DateOnly.FromDateTime(draft.Start.Date)
                && observed.AllDayEnd == DateOnly.FromDateTime(draft.End.Date)
            : !observed.IsAllDay
                && observed.Start.ToUnixTimeSeconds() == draft.Start.ToUnixTimeSeconds()
                && observed.End.ToUnixTimeSeconds() == draft.End.ToUnixTimeSeconds();
        return observed.Title == draft.Title
            && observed.Location == draft.Location
            && observed.Notes == draft.Notes
            && timeMatches;
    }

    private static string CapabilityEventId(string idempotencyKey)
    {
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey)))
            .ToLowerInvariant();
        return $"hp{digest}";
    }

    internal static CalendarSource SelectWritableSourceForCapability(
        IReadOnlyList<CalendarSource> sources,
        string? requestedCalendarId)
    {
        if (requestedCalendarId is not null)
        {
            return sources.FirstOrDefault(item => item.Id == requestedCalendarId && item.CanWrite)
                ?? throw new GoogleCalendarApiException("calendar_read_only", "The requested calendar is not writable.");
        }

        return sources.FirstOrDefault(item => item.CanWrite && item.IsPrimary)
            ?? sources.FirstOrDefault(item => item.CanWrite)
            ?? throw new GoogleCalendarApiException("calendar_read_only", "No writable calendar is available.");
    }

    public async Task<CalendarProviderState> UpdateEventAsync(
        CalendarEventDraft draft,
        CancellationToken cancellationToken = default)
    {
        var normalized = draft.Normalized();
        try
        {
            EnsureWritableEvent(normalized.CalendarId, normalized.EventId);
            var revision = _connectionRevision;
            await _apiClient.UpdateEventAsync(normalized, cancellationToken);
            return await AfterMutationAsync(revision, cancellationToken);
        }
        catch (Exception ex) when (ex is GoogleOAuthException or GoogleCalendarApiException or HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            SetFailure(ex);
            return BuildState();
        }
    }

    public async Task<CalendarProviderState> DeleteEventAsync(
        string calendarId,
        string eventId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            EnsureWritableEvent(calendarId, eventId);
            var revision = _connectionRevision;
            await _apiClient.DeleteEventAsync(calendarId, eventId, cancellationToken);
            return await AfterMutationAsync(revision, cancellationToken);
        }
        catch (Exception ex) when (ex is GoogleOAuthException or GoogleCalendarApiException or HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            SetFailure(ex);
            return BuildState();
        }
    }

    private async Task<CalendarProviderState> AfterMutationAsync(int revision, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (revision != _connectionRevision) return BuildState() with { MutationSucceeded = true };
            _recentMonths.Clear();
            _snapshot = null;
        }
        var state = await LoadMonthAsync(_monthAnchor, cancellationToken);
        return state with { MutationSucceeded = true };
    }

    private IEnumerable<CalendarSource> WritableSources()
    {
        return (_snapshot?.Sources ?? []).Where(source => source.CanWrite);
    }

    private void EnsureWritableCalendar(string calendarId)
    {
        lock (_lock)
        {
            var source = _snapshot?.Sources.FirstOrDefault(item => string.Equals(item.Id, calendarId, StringComparison.Ordinal));
            if (source is not null && !source.CanWrite)
            {
                throw new InvalidOperationException("This calendar is read-only.");
            }
        }
    }

    private void EnsureWritableEvent(string calendarId, string? eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId))
        {
            throw new InvalidOperationException("Missing Google Calendar event ID.");
        }

        lock (_lock)
        {
            var existing = _snapshot?.Events.FirstOrDefault(item =>
                string.Equals(item.CalendarId, calendarId, StringComparison.Ordinal)
                && string.Equals(item.GoogleEventId, eventId, StringComparison.Ordinal));
            if (existing is not null && !existing.CalendarCanWrite)
            {
                throw new InvalidOperationException("This calendar is read-only.");
            }
        }
    }

    private void SetFailure(Exception ex)
    {
        lock (_lock)
        {
            _connectionStatus = ex is GoogleOAuthException { RequiresReconnect: true }
                or GoogleCalendarApiException { RequiresReconnect: true }
                ? "needs_reconnect"
                : _connectionStatus;
            _loadStatus = "failed";
            _message = SafeMessage(ex);
        }
    }

    private void RefreshConnectionStatus()
    {
        if (_connectionStatus == "signing_in")
        {
            return;
        }

        if (!_oauth.IsConfigured)
        {
            if (_snapshot != null || _recentMonths.Count > 0) ResetMonths();
            _connectionStatus = "missing_configuration";
            return;
        }

        _connectionStatus = _oauth.StoredCredentialStatus() switch
        {
            GoogleOAuthStoredCredentialStatus.Ready when _connectionStatus == "needs_reconnect" => "needs_reconnect",
            GoogleOAuthStoredCredentialStatus.Ready => "signed_in",
            GoogleOAuthStoredCredentialStatus.NeedsReconnect => "needs_reconnect",
            _ => "signed_out"
        };
        if (_connectionStatus != "signed_in" && (_snapshot != null || _recentMonths.Count > 0)) ResetMonths();
    }

    private string ResolveMessage()
    {
        if (!string.IsNullOrWhiteSpace(_message))
        {
            return _message;
        }

        return _connectionStatus switch
        {
            "missing_configuration" => "Google OAuth の設定が必要です。",
            "needs_reconnect" => "Google Calendar に再接続してください。",
            "signed_in" => "Google Calendar に接続済みです。",
            _ => "Google Calendar に接続してください。"
        };
    }

    private static CalendarSnapshot EmptySnapshot(DateTimeOffset monthAnchor)
    {
        var firstDay = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        var range = CalendarDateMath.VisibleGridRange(monthAnchor.LocalDateTime, firstDay);
        return new CalendarSnapshot(
            [],
            [],
            range.Start,
            range.End,
            new DateTimeOffset(CalendarDateMath.StartOfMonth(monthAnchor.LocalDateTime)),
            DateTimeOffset.UtcNow);
    }

    internal static CalendarSetupInstructions SetupInstructions()
    {
        return new CalendarSetupInstructions(
            GoogleOAuthConfiguration.ConfigurationPath,
            [
                "Google Cloud Console で Google Calendar API を有効化します。",
                "Google Auth Platform の Clients で Desktop app の OAuth クライアントを作成します。",
                "%APPDATA%\\HoverPocket\\oauth.json にダウンロードした JSON を配置します。",
                "JSON を配置した後、HoverPocket を終了して再起動します。",
                "必要な scope は calendar.events と calendar.calendarlist.readonly です。予定の作成/編集とカレンダー一覧取得に限定します。"
            ],
            [
                "Enable the Google Calendar API in Google Cloud Console.",
                "Create a Desktop app OAuth client in Google Auth Platform > Clients.",
                "Place the downloaded JSON at %APPDATA%\\HoverPocket\\oauth.json.",
                "After placing the JSON, quit and restart HoverPocket.",
                "HoverPocket requests calendar.events and calendar.calendarlist.readonly only, for event writes and calendar-list reads."
            ]);
    }

    private static string SafeMessage(Exception ex)
    {
        return ex switch
        {
            GoogleOAuthException oauth => oauth.Message,
            GoogleCalendarApiException api => api.Message,
            TaskCanceledException => "Google Calendar request timed out.",
            HttpRequestException => "Google Calendar network request failed.",
            _ => ex.Message
        };
    }
}
