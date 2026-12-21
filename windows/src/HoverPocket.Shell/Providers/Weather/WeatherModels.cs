using System.Globalization;

namespace HoverPocket.Shell.Providers.Weather;

internal sealed record WeatherLocation(
    string Id, string Name, string? AdministrativeArea, string? Country, string? CountryCode,
    double Latitude, double Longitude, string? TimezoneIdentifier, string Source, string? LegacyRegionID = null)
{
    public static WeatherLocation Default => WeatherRegions.All.Single(region => region.Id == "13").Location;

    public bool IsValid => !string.IsNullOrWhiteSpace(Id) && Id.Length <= 160
        && Name is { Length: <= 160 } && AdministrativeArea?.Length is not > 160 && Country?.Length is not > 160
        && CountryCode?.Length is not > 2 && TimezoneIdentifier?.Length is not > 100
        && double.IsFinite(Latitude) && Latitude is >= -90 and <= 90
        && double.IsFinite(Longitude) && Longitude is >= -180 and <= 180
        && Source is "japaneseRegion" or "search" or "currentLocation";

    public string ResolveScale(string unit) => unit switch
    {
        "celsius" => "celsius",
        "fahrenheit" => "fahrenheit",
        _ => (CountryCode is null ? !RegionInfo.CurrentRegion.IsMetric
            : new[] { "BS", "BZ", "KY", "FM", "MH", "PW", "US" }.Contains(CountryCode.ToUpperInvariant()))
                ? "fahrenheit" : "celsius"
    };
}

internal sealed record WeatherRegion(string Id, string JapaneseName, string EnglishName,
    string CityJapanese, string CityEnglish, double Latitude, double Longitude)
{
    public WeatherLocation Location => new(Id, CityJapanese, JapaneseName, "日本", "JP",
        Latitude, Longitude, "Asia/Tokyo", "japaneseRegion", Id);
}

internal sealed record WeatherCondition(string Symbol, string Japanese, string English);

internal sealed record WeatherObservation(string? StationName, string? StationNameEnglish, string ObservedAt);

internal sealed record WeatherAttribution(
    string? PublishingOffice,
    string? ReportDatetime,
    string ForecastUrl,
    string? ObservationUrl);

internal sealed record WeatherDay(
    string Date,
    int WeatherCode,
    double? HighTemperature,
    double? LowTemperature,
    int? PrecipitationProbability,
    WeatherCondition? Condition = null,
    string? Detail = null,
    bool HighObserved = false,
    bool LowObserved = false);

internal sealed record WeatherForecast(
    string LocationID,
    string TemperatureScale,
    string TimezoneIdentifier,
    DateTimeOffset FetchedAt,
    double? CurrentTemperature,
    int CurrentWeatherCode,
    WeatherDay[] Days,
    string Source = "open-meteo",
    WeatherCondition? CurrentCondition = null,
    WeatherObservation? CurrentObservation = null,
    WeatherAttribution? Attribution = null,
    string? Notice = null)
{
    public bool IsValid => Validate();

    private bool Validate()
    {
        if (string.IsNullOrWhiteSpace(TimezoneIdentifier)) return false;
        if (Source is not ("jma" or "open-meteo")) return false;
        if (CurrentTemperature is { } current && !double.IsFinite(current)) return false;
        if (Days is not { Length: >= 1 and <= 8 }) return false;
        DateOnly firstDate = default;
        for (var i = 0; i < Days.Length; i++)
        {
            var day = Days[i];
            if (day is null) return false;
            if (!DateOnly.TryParseExact(day.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return false;
            if (i == 0) firstDate = date;
            else if (date != firstDate.AddDays(i)) return false;
            if (day.HighTemperature is { } high && !double.IsFinite(high)) return false;
            if (day.LowTemperature is { } low && !double.IsFinite(low)) return false;
            if (day.PrecipitationProbability is { } pop && pop is < 0 or > 100) return false;
        }
        return true;
    }
}

internal sealed record WeatherState(WeatherLocation Location, string TemperatureScale,
    WeatherForecast? Forecast, bool IsStale, string? Error);
