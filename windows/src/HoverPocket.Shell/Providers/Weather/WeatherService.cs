using System.Globalization;
using System.Text.Json;

namespace HoverPocket.Shell.Providers.Weather;

internal sealed class WeatherService
{
    public const string OpenMeteoUrl = "https://open-meteo.com/";
    private const string JmaAllowedPrefix = "https://www.jma.go.jp/bosai/";
    private static readonly HttpClient SharedClient = new() { Timeout = TimeSpan.FromSeconds(12) };
    private readonly HttpClient _client;
    private readonly JmaWeatherSource _jma;

    internal Func<DateTimeOffset> Clock { get; }

    public WeatherService(HttpClient? client = null, string? jmaConstsDirectory = null, Func<DateTimeOffset>? clock = null)
    {
        _client = client ?? SharedClient;
        Clock = clock ?? (() => DateTimeOffset.UtcNow);
        _jma = new JmaWeatherSource(_client, jmaConstsDirectory, Clock);
    }

    public static Uri ForecastUri(WeatherLocation location, string scale)
    {
        if (!location.IsValid || scale is not ("celsius" or "fahrenheit"))
            throw new ArgumentException("Invalid weather location or unit.");
        return new Uri("https://api.open-meteo.com/v1/forecast?latitude="
            + location.Latitude.ToString("F5", CultureInfo.InvariantCulture)
            + "&longitude=" + location.Longitude.ToString("F5", CultureInfo.InvariantCulture)
            + "&current=temperature_2m,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max"
            + "&timezone=auto&forecast_days=8&temperature_unit=" + scale);
    }

    public async Task<WeatherForecast> FetchAsync(WeatherLocation location, string scale, CancellationToken token)
    {
        if (!location.IsValid || scale is not ("celsius" or "fahrenheit"))
            throw new ArgumentException("Invalid weather location or unit.");

        string? notice = null;
        if (string.Equals(location.CountryCode, "JP", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                return await _jma.FetchAsync(location, scale, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) when (IsRecoverableJmaError(error))
            {
                notice = "jma_unavailable";
            }
        }
        else if (string.IsNullOrWhiteSpace(location.CountryCode))
        {
            var useJma = false;
            try
            {
                useJma = await _jma.ShouldUseJmaAsync(location, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) when (IsRecoverableJmaError(error))
            {
                if (IsRoughlyInJapan(location)) notice = "jma_unavailable";
            }

            if (useJma)
            {
                try
                {
                    return await _jma.FetchAsync(location, scale, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception error) when (IsRecoverableJmaError(error))
                {
                    notice = "jma_unavailable";
                }
            }
        }

        using var json = await GetJsonAsync(ForecastUri(location, scale), token);
        return Decode(json.RootElement, location.Id, scale, Clock(), notice);
    }

    internal static WeatherForecast Decode(
        JsonElement root,
        string locationId,
        string scale,
        DateTimeOffset? fetchedAt = null,
        string? notice = null)
    {
        var current = root.GetProperty("current");
        var daily = root.GetProperty("daily");
        var fields = new[] { "time", "weather_code", "temperature_2m_max", "temperature_2m_min", "precipitation_probability_max" };
        if (fields.Any(field => daily.GetProperty(field).GetArrayLength() < 8))
            throw new JsonException("Incomplete forecast.");
        var days = Enumerable.Range(0, 8).Select(index => new WeatherDay(
            daily.GetProperty("time")[index].GetString()!,
            daily.GetProperty("weather_code")[index].GetInt32(),
            daily.GetProperty("temperature_2m_max")[index].GetDouble(),
            daily.GetProperty("temperature_2m_min")[index].GetDouble(),
            daily.GetProperty("precipitation_probability_max")[index].GetInt32())).ToArray();
        var forecast = new WeatherForecast(
            locationId,
            scale,
            root.GetProperty("timezone").GetString()!,
            (fetchedAt ?? DateTimeOffset.UtcNow).ToUniversalTime(),
            current.GetProperty("temperature_2m").GetDouble(),
            current.GetProperty("weather_code").GetInt32(),
            days,
            Source: "open-meteo",
            Attribution: new WeatherAttribution(null, null, OpenMeteoUrl, null),
            Notice: notice);
        if (!forecast.IsValid) throw new JsonException("Invalid forecast.");
        return forecast;
    }

    internal static string ResolveAttributionUrl(WeatherForecast? forecast, string? target)
    {
        var candidate = forecast is { Source: "jma" }
            ? string.Equals(target, "observation", StringComparison.OrdinalIgnoreCase)
                ? forecast.Attribution?.ObservationUrl ?? forecast.Attribution?.ForecastUrl
                : forecast.Attribution?.ForecastUrl
            : OpenMeteoUrl;
        if (!IsAllowedAttributionUrl(candidate))
            throw new InvalidOperationException("Unsupported weather attribution URL.");
        return candidate!;
    }

    internal static bool IsAllowedAttributionUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (string.Equals(url, OpenMeteoUrl, StringComparison.Ordinal)) return true;
        if (!url.StartsWith(JmaAllowedPrefix, StringComparison.Ordinal)) return false;
        if (url.Any(char.IsControl) || url.Any(char.IsWhiteSpace)) return false;
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && string.Equals(uri.Host, "www.jma.go.jp", StringComparison.Ordinal)
            && uri.IsDefaultPort
            && uri.AbsolutePath.StartsWith("/bosai/", StringComparison.Ordinal)
            && !uri.AbsolutePath.Contains("..", StringComparison.Ordinal);
    }

    public async Task<WeatherLocation[]> SearchAsync(string query, string language, CancellationToken token)
    {
        query = query.Trim();
        if (query.Length is < 2 or > 120) throw new ArgumentException("Enter 2–120 characters.");
        var uri = new Uri("https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(query)
            + "&count=8&format=json&language=" + (language == "en" ? "en" : "ja"));
        using var json = await GetJsonAsync(uri, token);
        if (!json.RootElement.TryGetProperty("results", out var results)) return [];
        return results.EnumerateArray().Take(8).Select(result => new WeatherLocation(
            "geonames:" + result.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture),
            result.GetProperty("name").GetString()!, OptionalString(result, "admin1"), OptionalString(result, "country"),
            OptionalString(result, "country_code"), result.GetProperty("latitude").GetDouble(),
            result.GetProperty("longitude").GetDouble(), OptionalString(result, "timezone"), "search"))
            .Where(location => location.IsValid).ToArray();
    }

    private async Task<JsonDocument> GetJsonAsync(Uri uri, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        token = timeout.Token;
        using var response = await _client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(1_048_576, token);
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token), new JsonDocumentOptions { MaxDepth = 16 });
    }

    private static bool IsRecoverableJmaError(Exception error) =>
        error is HttpRequestException or OperationCanceledException or JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException
            or ArgumentException or IndexOutOfRangeException;

    private static bool IsRoughlyInJapan(WeatherLocation location) =>
        location.Latitude is >= 20.0 and <= 46.0 && location.Longitude is >= 122.0 and <= 154.0;

    private static string? OptionalString(JsonElement item, string key) =>
        item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
