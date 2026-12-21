using System.Globalization;
using System.Text;
using System.Text.Json;

namespace HoverPocket.Shell.Providers.Weather;

internal sealed class JmaWeatherSource
{
    private static readonly Uri ForecastAreaUri = new("https://www.jma.go.jp/bosai/forecast/const/forecast_area.json");
    private static readonly Uri WeekArea05Uri = new("https://www.jma.go.jp/bosai/forecast/const/week_area05.json");
    private static readonly Uri WeekAreaUri = new("https://www.jma.go.jp/bosai/forecast/const/week_area.json");
    private static readonly Uri AmedasTableUri = new("https://www.jma.go.jp/bosai/amedas/const/amedastable.json");
    private static readonly Uri LatestTimeUri = new("https://www.jma.go.jp/bosai/amedas/data/latest_time.txt");
    private static readonly TimeSpan ConstsTtl = TimeSpan.FromDays(7);
    private const long MaxResponseBytes = 1_048_576;

    private readonly HttpClient _client;
    private readonly string? _constsDirectory;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SemaphoreSlim _constsGate = new(1, 1);

    private CachedValue<IReadOnlyDictionary<string, IReadOnlyList<JmaForecastAreaEntry>>>? _forecastArea;
    private CachedValue<IReadOnlyDictionary<string, string[]>>? _weekArea05;
    private CachedValue<IReadOnlyDictionary<string, IReadOnlyList<JmaWeekAreaEntry>>>? _weekArea;
    private CachedValue<IReadOnlyDictionary<string, JmaAmedasStation>>? _amedasTable;

    public JmaWeatherSource(HttpClient client, string? constsDirectory = null, Func<DateTimeOffset>? clock = null)
    {
        _client = client;
        _constsDirectory = constsDirectory;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public async Task<bool> ShouldUseJmaAsync(WeatherLocation location, CancellationToken token)
    {
        if (string.Equals(location.CountryCode, "JP", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.IsNullOrWhiteSpace(location.CountryCode))
            return false;

        var table = await LoadAmedasTableAsync(token);
        var nearest = JmaForecastParser.NearestTempStations(table, location.Latitude, location.Longitude, 1);
        return nearest.Count > 0 && nearest[0].DistanceKm <= JmaForecastParser.CurrentLocationMaxDistanceKm;
    }

    public async Task<WeatherForecast> FetchAsync(WeatherLocation location, string scale, CancellationToken token)
    {
        var consts = await LoadConstantsAsync(token);
        var prefecture = JmaForecastParser.ResolvePrefectureCode(location);
        var resolved = JmaForecastParser.ResolveForecastArea(consts, location.Latitude, location.Longitude, prefecture)
            ?? throw new InvalidOperationException("No JMA forecast area found.");

        using var forecastJson = await GetJsonAsync(ForecastUri(resolved.Office), token);
        var nearestStations = JmaForecastParser.NearestTempStations(consts.AmedasTable, location.Latitude, location.Longitude, 3);
        var observation = await TryFetchObservationAsync(nearestStations, token);
        var fallbackStationCode = nearestStations.Count > 0 ? nearestStations[0].Station.Code : resolved.ForecastStation;
        return JmaForecastParser.BuildForecast(consts, forecastJson.RootElement, location, scale, _clock(), observation, fallbackStationCode);
    }

    internal static Uri ForecastUri(string office) =>
        new($"https://www.jma.go.jp/bosai/forecast/data/forecast/{office}.json");

    internal static Uri AmedasPointUri(string station, DateTimeOffset latestTimeJst)
    {
        var jst = latestTimeJst.ToOffset(JmaForecastParser.JstOffset);
        var blockHour = (jst.Hour / 3) * 3;
        return new Uri($"https://www.jma.go.jp/bosai/amedas/data/point/{station}/{jst:yyyyMMdd}_{blockHour:D2}.json");
    }

    private async Task<JmaObservation?> TryFetchObservationAsync(
        IReadOnlyList<(double DistanceKm, JmaAmedasStation Station)> candidates,
        CancellationToken token)
    {
        if (candidates.Count == 0) return null;
        DateTimeOffset latestTime;
        try
        {
            var rawTime = (await GetTextAsync(LatestTimeUri, token)).Trim();
            latestTime = DateTimeOffset.Parse(rawTime, CultureInfo.InvariantCulture).ToOffset(JmaForecastParser.JstOffset);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or FormatException or InvalidOperationException)
        {
            return null;
        }

        foreach (var (_, station) in candidates)
        {
            try
            {
                using var doc = await GetJsonAsync(AmedasPointUri(station.Code, latestTime), token);
                var obs = JmaForecastParser.ParseObservation([doc.RootElement], latestTime, station);
                if (obs is { Temp: not null }) return obs;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException
                or FormatException or InvalidOperationException or KeyNotFoundException)
            {
                // Try the next nearest temperature station.
            }
        }
        return null;
    }

    private async Task<IReadOnlyDictionary<string, JmaAmedasStation>> LoadAmedasTableAsync(CancellationToken token)
    {
        await _constsGate.WaitAsync(token);
        try
        {
            _amedasTable = await LoadConstFileAsync("amedastable.json", AmedasTableUri, JmaForecastParser.ParseAmedasTable, _amedasTable, token);
            return _amedasTable.Value;
        }
        finally { _constsGate.Release(); }
    }

    private async Task<JmaConstants> LoadConstantsAsync(CancellationToken token)
    {
        await _constsGate.WaitAsync(token);
        try
        {
            _amedasTable = await LoadConstFileAsync("amedastable.json", AmedasTableUri, JmaForecastParser.ParseAmedasTable, _amedasTable, token);
            _forecastArea = await LoadConstFileAsync("forecast_area.json", ForecastAreaUri, JmaForecastParser.ParseForecastArea, _forecastArea, token);
            _weekArea05 = await LoadConstFileAsync("week_area05.json", WeekArea05Uri, JmaForecastParser.ParseWeekArea05, _weekArea05, token);
            _weekArea = await LoadConstFileAsync("week_area.json", WeekAreaUri, JmaForecastParser.ParseWeekArea, _weekArea, token);
            return new JmaConstants(_forecastArea.Value, _weekArea05.Value, _weekArea.Value, _amedasTable.Value);
        }
        finally { _constsGate.Release(); }
    }

    private async Task<CachedValue<T>> LoadConstFileAsync<T>(
        string fileName,
        Uri uri,
        Func<JsonElement, T> parser,
        CachedValue<T>? memoryCache,
        CancellationToken token)
    {
        var now = _clock();
        if (memoryCache is not null && IsFresh(memoryCache.FetchedAt, now))
            return memoryCache;

        var diskCache = TryReadConstCache(fileName, parser);
        if (diskCache is not null && IsFresh(diskCache.FetchedAt, now))
            return diskCache;

        var staleFallback = diskCache ?? memoryCache;
        try
        {
            var bytes = await GetBytesAsync(uri, token);
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
            var parsed = parser(doc.RootElement);
            var fetchedAt = _clock();
            TryWriteConstCache(fileName, bytes, fetchedAt);
            return new CachedValue<T>(parsed, fetchedAt);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error) when (staleFallback is not null && (error is HttpRequestException or OperationCanceledException
            or JsonException or InvalidOperationException or FormatException or KeyNotFoundException))
        {
            return staleFallback;
        }
    }

    private static bool IsFresh(DateTimeOffset fetchedAt, DateTimeOffset now)
    {
        var age = now - fetchedAt;
        return age >= TimeSpan.Zero && age < ConstsTtl;
    }

    private CachedValue<T>? TryReadConstCache<T>(string fileName, Func<JsonElement, T> parser)
    {
        if (string.IsNullOrWhiteSpace(_constsDirectory)) return null;
        var path = Path.Combine(_constsDirectory, fileName);
        var metaPath = path + ".meta";
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > MaxResponseBytes) return null;
            var bytes = File.ReadAllBytes(path);
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
            var parsed = parser(doc.RootElement);
            var fetchedAt = File.Exists(metaPath)
                && DateTimeOffset.TryParse(File.ReadAllText(metaPath).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var metaTime)
                ? metaTime
                : new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
            return new CachedValue<T>(parsed, fetchedAt);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    private void TryWriteConstCache(string fileName, byte[] bytes, DateTimeOffset fetchedAt)
    {
        if (string.IsNullOrWhiteSpace(_constsDirectory)) return;
        try
        {
            Directory.CreateDirectory(_constsDirectory);
            var path = Path.Combine(_constsDirectory, fileName);
            var tmp = path + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, path, true);

            var metaPath = path + ".meta";
            var metaTmp = metaPath + ".tmp";
            File.WriteAllText(metaTmp, fetchedAt.ToString("O", CultureInfo.InvariantCulture), Encoding.UTF8);
            File.Move(metaTmp, metaPath, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Continue with in-memory constants when cache directory is unavailable.
        }
    }

    private async Task<JsonDocument> GetJsonAsync(Uri uri, CancellationToken token)
    {
        var bytes = await GetBytesAsync(uri, token);
        return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
    }

    private async Task<string> GetTextAsync(Uri uri, CancellationToken token) =>
        Encoding.UTF8.GetString(await GetBytesAsync(uri, token));

    private async Task<byte[]> GetBytesAsync(Uri uri, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        var linked = timeout.Token;
        using var response = await _client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, linked);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(MaxResponseBytes, linked);
        return await response.Content.ReadAsByteArrayAsync(linked);
    }

    private sealed record CachedValue<T>(T Value, DateTimeOffset FetchedAt);
}
