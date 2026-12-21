using System.Globalization;
using System.Text;
using System.Text.Json;

namespace HoverPocket.Shell.Providers.Weather;

internal sealed record JmaForecastAreaEntry(string Class10, string[] Amedas);

internal sealed record JmaWeekAreaEntry(string Week, string Amedas);

internal sealed record JmaAmedasStation(
    string Code,
    double Latitude,
    double Longitude,
    string Elems,
    string? KjName,
    string? EnName);

internal sealed record JmaConstants(
    IReadOnlyDictionary<string, IReadOnlyList<JmaForecastAreaEntry>> ForecastArea,
    IReadOnlyDictionary<string, string[]> WeekArea05,
    IReadOnlyDictionary<string, IReadOnlyList<JmaWeekAreaEntry>> WeekArea,
    IReadOnlyDictionary<string, JmaAmedasStation> AmedasTable);

internal sealed record JmaResolvedArea(double DistanceKm, string Office, string Class10, string ForecastStation);

internal sealed record JmaObservation(
    double? Temp,
    DateTimeOffset ObservedAt,
    DateOnly Date,
    double? Max,
    double? Min,
    JmaAmedasStation? Station);

internal static class JmaForecastParser
{
    public static readonly TimeSpan JstOffset = TimeSpan.FromHours(9);
    public const double CurrentLocationMaxDistanceKm = 30.0;

    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        var p1 = lat1 * (Math.PI / 180.0);
        var p2 = lat2 * (Math.PI / 180.0);
        var dp = p2 - p1;
        var dl = (lon2 - lon1) * (Math.PI / 180.0);
        var sinDp = Math.Sin(dp / 2.0);
        var sinDl = Math.Sin(dl / 2.0);
        var a = sinDp * sinDp + Math.Cos(p1) * Math.Cos(p2) * sinDl * sinDl;
        return 6371.0 * 2.0 * Math.Asin(Math.Sqrt(Math.Clamp(a, 0.0, 1.0)));
    }

    public static string? ResolvePrefectureCode(WeatherLocation location)
    {
        if (!string.IsNullOrWhiteSpace(location.LegacyRegionID))
            return location.LegacyRegionID.Trim();
        if (!string.Equals(location.CountryCode, "JP", StringComparison.OrdinalIgnoreCase))
            return null;
        return MatchPrefectureName(location.AdministrativeArea);
    }

    public static string? MatchPrefectureName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var trimmed = name.Trim();
        foreach (var region in WeatherRegions.All)
        {
            if (string.Equals(trimmed, region.JapaneseName, StringComparison.Ordinal))
                return region.Id;
            if (region.JapaneseName.Length > 1 && region.JapaneseName[^1] is '都' or '府' or '県'
                && string.Equals(trimmed, region.JapaneseName[..^1], StringComparison.Ordinal))
                return region.Id;
        }

        var normalized = StripDiacritics(trimmed);
        foreach (var region in WeatherRegions.All)
        {
            if (normalized.Equals(region.EnglishName, StringComparison.OrdinalIgnoreCase))
                return region.Id;
            if (normalized.Length > region.EnglishName.Length
                && normalized.StartsWith(region.EnglishName, StringComparison.OrdinalIgnoreCase)
                && normalized[region.EnglishName.Length] is ' ' or '-')
                return region.Id;
        }

        return null;
    }

    public static JmaResolvedArea? ResolveForecastArea(JmaConstants consts, double lat, double lon, string? prefecture = null)
    {
        if (!string.IsNullOrWhiteSpace(prefecture)
            && !consts.ForecastArea.Keys.Any(office => office.Length >= 2 && office.AsSpan(0, 2).SequenceEqual(prefecture.AsSpan())))
        {
            prefecture = null;
        }

        JmaResolvedArea? best = null;
        foreach (var (office, entries) in consts.ForecastArea)
        {
            if (!string.IsNullOrWhiteSpace(prefecture)
                && (office.Length < 2 || !office.AsSpan(0, 2).SequenceEqual(prefecture.AsSpan())))
                continue;
            foreach (var entry in entries)
            {
                foreach (var station in entry.Amedas)
                {
                    if (!consts.AmedasTable.TryGetValue(station, out var st)) continue;
                    var distance = DistanceKm(lat, lon, st.Latitude, st.Longitude);
                    if (best is null || distance < best.DistanceKm)
                        best = new JmaResolvedArea(distance, office, entry.Class10, station);
                }
            }
        }
        return best;
    }

    public static IReadOnlyList<(double DistanceKm, JmaAmedasStation Station)> NearestTempStations(
        IReadOnlyDictionary<string, JmaAmedasStation> table,
        double lat,
        double lon,
        int count = 3)
    {
        return table.Values
            .Where(station => station.Elems.Length > 0 && station.Elems[0] == '1')
            .Select(station => (DistanceKm: DistanceKm(lat, lon, station.Latitude, station.Longitude), Station: station))
            .OrderBy(item => item.DistanceKm)
            .ThenBy(item => item.Station.Code, StringComparer.Ordinal)
            .Take(count)
            .ToArray();
    }

    public static JmaConstants ParseConstants(
        JsonElement forecastAreaRoot,
        JsonElement weekArea05Root,
        JsonElement weekAreaRoot,
        JsonElement amedasTableRoot) =>
        new(
            ParseForecastArea(forecastAreaRoot),
            ParseWeekArea05(weekArea05Root),
            ParseWeekArea(weekAreaRoot),
            ParseAmedasTable(amedasTableRoot));

    public static IReadOnlyDictionary<string, IReadOnlyList<JmaForecastAreaEntry>> ParseForecastArea(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("forecast_area must be an object.");
        var result = new Dictionary<string, IReadOnlyList<JmaForecastAreaEntry>>(StringComparer.Ordinal);
        foreach (var office in root.EnumerateObject())
        {
            if (office.Value.ValueKind != JsonValueKind.Array) continue;
            var entries = new List<JmaForecastAreaEntry>();
            foreach (var item in office.Value.EnumerateArray())
            {
                var class10 = OptionalString(item, "class10");
                if (string.IsNullOrWhiteSpace(class10) || !item.TryGetProperty("amedas", out var amedasEl) || amedasEl.ValueKind != JsonValueKind.Array)
                    continue;
                var stations = amedasEl.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString()!)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .ToArray();
                entries.Add(new JmaForecastAreaEntry(class10, stations));
            }
            if (entries.Count > 0) result[office.Name] = entries;
        }
        return result;
    }

    public static IReadOnlyDictionary<string, string[]> ParseWeekArea05(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("week_area05 must be an object.");
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var prop in root.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Array) continue;
            result[prop.Name] = prop.Value.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString()!)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray();
        }
        return result;
    }

    public static IReadOnlyDictionary<string, IReadOnlyList<JmaWeekAreaEntry>> ParseWeekArea(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("week_area must be an object.");
        var result = new Dictionary<string, IReadOnlyList<JmaWeekAreaEntry>>(StringComparer.Ordinal);
        foreach (var office in root.EnumerateObject())
        {
            if (office.Value.ValueKind != JsonValueKind.Array) continue;
            var entries = new List<JmaWeekAreaEntry>();
            foreach (var item in office.Value.EnumerateArray())
            {
                var week = OptionalString(item, "week");
                var amedas = OptionalString(item, "amedas");
                if (!string.IsNullOrWhiteSpace(week) && !string.IsNullOrWhiteSpace(amedas))
                    entries.Add(new JmaWeekAreaEntry(week, amedas));
            }
            result[office.Name] = entries;
        }
        return result;
    }

    public static IReadOnlyDictionary<string, JmaAmedasStation> ParseAmedasTable(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("amedastable must be an object.");
        var result = new Dictionary<string, JmaAmedasStation>(StringComparer.Ordinal);
        foreach (var prop in root.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Object) continue;
            if (!TryReadCoordinate(prop.Value, "lat", out var lat) || !TryReadCoordinate(prop.Value, "lon", out var lon))
                continue;
            var elems = OptionalString(prop.Value, "elems") ?? string.Empty;
            var kjName = OptionalString(prop.Value, "kjName");
            var enName = OptionalString(prop.Value, "enName");
            result[prop.Name] = new JmaAmedasStation(prop.Name, lat, lon, elems, kjName, enName);
        }
        return result;
    }

    public static JmaObservation? ParseObservation(
        IEnumerable<JsonElement> points,
        DateTimeOffset cutoff,
        JmaAmedasStation? station = null)
    {
        var jstCutoff = cutoff.ToOffset(JstOffset);
        var entries = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var point in points)
        {
            if (point.ValueKind != JsonValueKind.Object) continue;
            foreach (var prop in point.EnumerateObject())
                entries[prop.Name] = prop.Value;
        }

        string? latestKey = null;
        DateTimeOffset latestAt = default;
        foreach (var key in entries.Keys)
        {
            if (!DateTime.TryParseExact(key, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                continue;
            var at = new DateTimeOffset(dt, JstOffset);
            if (at > jstCutoff) continue;
            if (latestKey is null || string.CompareOrdinal(key, latestKey) > 0)
            {
                latestKey = key;
                latestAt = at;
            }
        }

        if (latestKey is null) return null;
        var value = entries[latestKey];
        if (value.ValueKind != JsonValueKind.Object) return null;
        var midnight = latestAt.Hour == 0 && latestAt.Minute == 0;
        return new JmaObservation(
            ReadQualityZeroDouble(value, "temp"),
            latestAt,
            DateOnly.FromDateTime(latestAt.DateTime),
            midnight ? null : ReadQualityZeroDouble(value, "maxTemp"),
            midnight ? null : ReadQualityZeroDouble(value, "minTemp"),
            station);
    }

    public static WeatherForecast BuildForecast(
        JmaConstants consts,
        JsonElement forecastRoot,
        WeatherLocation location,
        string scale,
        DateTimeOffset now,
        IEnumerable<JsonElement> observationPoints,
        JmaAmedasStation? observationStation = null)
    {
        var observation = ParseObservation(observationPoints, now, observationStation);
        return BuildForecast(consts, forecastRoot, location, scale, now, observation, observationStation?.Code);
    }

    public static WeatherForecast BuildForecast(
        JmaConstants consts,
        JsonElement forecastRoot,
        WeatherLocation location,
        string scale,
        DateTimeOffset now,
        JmaObservation? observation,
        string? fallbackObservationStationCode = null)
    {
        if (scale is not ("celsius" or "fahrenheit"))
            throw new ArgumentException("Invalid temperature scale.", nameof(scale));
        var prefecture = ResolvePrefectureCode(location);
        var resolved = ResolveForecastArea(consts, location.Latitude, location.Longitude, prefecture)
            ?? throw new InvalidOperationException("No JMA forecast area found.");
        if (forecastRoot.ValueKind != JsonValueKind.Array || forecastRoot.GetArrayLength() < 1)
            throw new JsonException("Invalid JMA forecast root.");

        var shortForecast = forecastRoot[0];
        var weekForecast = forecastRoot.GetArrayLength() > 1 ? forecastRoot[1] : (JsonElement?)null;
        var publishingOffice = OptionalString(shortForecast, "publishingOffice");
        var reportDatetimeText = shortForecast.GetProperty("reportDatetime").GetString()
            ?? throw new JsonException("Missing reportDatetime.");
        var report = ParseJstTime(reportDatetimeText);
        var jstNow = now.ToOffset(JstOffset);
        var today = DateOnly.FromDateTime(jstNow.DateTime);

        var shortTimeSeries = shortForecast.GetProperty("timeSeries");
        if (shortTimeSeries.ValueKind != JsonValueKind.Array || shortTimeSeries.GetArrayLength() < 3)
            throw new JsonException("Incomplete JMA short timeSeries.");
        var ts0 = shortTimeSeries[0];
        var ts1 = shortTimeSeries[1];
        var ts2 = shortTimeSeries[2];

        var a0 = FindArea(ts0, resolved.Class10) ?? throw new JsonException("Short weather area not found.");
        var a1 = FindArea(ts1, resolved.Class10) ?? throw new JsonException("Short pop area not found.");
        var a2 = FindArea(ts2, resolved.ForecastStation) ?? throw new JsonException("Short temperature station not found.");

        var codes = new Dictionary<DateOnly, string>();
        var details = new Dictionary<DateOnly, string>();
        var td0 = ts0.GetProperty("timeDefines");
        var wc0 = a0.GetProperty("weatherCodes");
        var hasWeathers = a0.TryGetProperty("weathers", out var w0) && w0.ValueKind == JsonValueKind.Array;
        for (var i = 0; i < td0.GetArrayLength(); i++)
        {
            var day = DayOf(td0[i].GetString()!);
            if (i < wc0.GetArrayLength())
            {
                var code = wc0[i].GetString();
                if (!string.IsNullOrEmpty(code)) codes[day] = code;
            }
            if (hasWeathers && i < w0.GetArrayLength())
            {
                var detail = w0[i].GetString();
                if (!string.IsNullOrEmpty(detail)) details[day] = detail.Replace("\u3000", string.Empty);
            }
        }

        var blocks = new List<(DateTimeOffset Start, double? Pop)>();
        var td1 = ts1.GetProperty("timeDefines");
        var pops1 = a1.GetProperty("pops");
        for (var i = 0; i < td1.GetArrayLength() && i < pops1.GetArrayLength(); i++)
            blocks.Add((ParseJstTime(td1[i].GetString()!), ParseNumber(pops1[i])));

        var temps = new Dictionary<DateTimeOffset, double?>();
        var td2 = ts2.GetProperty("timeDefines");
        var temps2 = a2.GetProperty("temps");
        for (var i = 0; i < td2.GetArrayLength() && i < temps2.GetArrayLength(); i++)
            temps[ParseJstTime(td2[i].GetString()!)] = ParseNumber(temps2[i]);

        var weekCodes = new Dictionary<DateOnly, string>();
        var weekPops = new Dictionary<DateOnly, double?>();
        var weekMin = new Dictionary<DateOnly, double?>();
        var weekMax = new Dictionary<DateOnly, double?>();

        if (weekForecast is { ValueKind: JsonValueKind.Object } week)
        {
            var weekTimeSeries = week.GetProperty("timeSeries");
            if (weekTimeSeries.ValueKind != JsonValueKind.Array || weekTimeSeries.GetArrayLength() < 2)
                throw new JsonException("Incomplete JMA week timeSeries.");
            var wts0 = weekTimeSeries[0];
            var wts1 = weekTimeSeries[1];

            var present = GetAreaCodes(wts0);
            if (present.Count == 0) throw new JsonException("Empty JMA week weather areas.");
            var weekArea = consts.WeekArea05.TryGetValue(resolved.Class10, out var candidates)
                ? candidates.FirstOrDefault(c => present.Contains(c, StringComparer.Ordinal)) ?? present[0]
                : present[0];
            var wa = FindArea(wts0, weekArea) ?? throw new JsonException("Week weather area not found.");
            var wtd0 = wts0.GetProperty("timeDefines");
            var wwc = wa.GetProperty("weatherCodes");
            var wpops = wa.GetProperty("pops");
            for (var i = 0; i < wtd0.GetArrayLength(); i++)
            {
                var day = DayOf(wtd0[i].GetString()!);
                if (i < wwc.GetArrayLength())
                {
                    var code = wwc[i].GetString();
                    if (!string.IsNullOrEmpty(code)) weekCodes[day] = code;
                }
                if (i < wpops.GetArrayLength())
                {
                    var pop = ParseNumber(wpops[i]);
                    if (pop.HasValue) weekPops[day] = pop;
                }
            }

            var stations = GetAreaCodes(wts1);
            if (stations.Count == 0) throw new JsonException("Empty JMA week temperature stations.");
            string? weekStation = null;
            if (consts.WeekArea.TryGetValue(resolved.Office, out var officeWeekEntries))
            {
                weekStation = officeWeekEntries
                    .Where(e => string.Equals(e.Week, weekArea, StringComparison.Ordinal)
                        && stations.Contains(e.Amedas, StringComparer.Ordinal))
                    .Select(e => e.Amedas)
                    .FirstOrDefault();
            }
            if (weekStation is null)
            {
                weekStation = stations
                    .Where(s => consts.AmedasTable.ContainsKey(s))
                    .OrderBy(s =>
                    {
                        var st = consts.AmedasTable[s];
                        return DistanceKm(location.Latitude, location.Longitude, st.Latitude, st.Longitude);
                    })
                    .FirstOrDefault() ?? stations[0];
            }

            var ws = FindArea(wts1, weekStation) ?? throw new JsonException("Week temperature station not found.");
            var wtd1 = wts1.GetProperty("timeDefines");
            var wtMin = ws.GetProperty("tempsMin");
            var wtMax = ws.GetProperty("tempsMax");
            for (var i = 0; i < wtd1.GetArrayLength(); i++)
            {
                var day = DayOf(wtd1[i].GetString()!);
                if (i < wtMin.GetArrayLength()) weekMin[day] = ParseNumber(wtMin[i]);
                if (i < wtMax.GetArrayLength()) weekMax[day] = ParseNumber(wtMax[i]);
            }
        }

        var days = new List<WeatherDay>(8);
        for (var offset = 0; offset < 8; offset++)
        {
            var d = today.AddDays(offset);
            var code = codes.GetValueOrDefault(d);
            if (string.IsNullOrEmpty(code)) code = weekCodes.GetValueOrDefault(d);
            if (string.IsNullOrEmpty(code)) break;

            double? pop = null;
            var remaining = d == today
                ? blocks.Where(b => DateOnly.FromDateTime(b.Start.DateTime) == d && b.Start.AddHours(6) > jstNow && b.Pop.HasValue)
                    .Select(b => b.Pop!.Value)
                    .ToList()
                : blocks.Where(b => DateOnly.FromDateTime(b.Start.DateTime) == d && b.Pop.HasValue)
                    .Select(b => b.Pop!.Value)
                    .ToList();
            if (remaining.Count > 0) pop = remaining.Max();
            else if (weekPops.TryGetValue(d, out var wp)) pop = wp;

            var midnight = new DateTimeOffset(d.Year, d.Month, d.Day, 0, 0, 0, JstOffset);
            temps.TryGetValue(midnight.AddHours(9), out var high);
            double? low = report < midnight && temps.TryGetValue(midnight, out var tLow) ? tLow : null;
            var highObserved = false;
            var lowObserved = false;

            if (high is null && weekMax.TryGetValue(d, out var wm)) high = wm;
            if (low is null && weekMin.TryGetValue(d, out var wn)) low = wn;

            if (d == today && observation is not null && observation.Date == today)
            {
                if (high is null && observation.Max.HasValue)
                {
                    high = observation.Max;
                    highObserved = true;
                }
                if (low is null && observation.Min.HasValue)
                {
                    low = observation.Min;
                    lowObserved = true;
                }
            }

            var cond = JmaWeatherCodes.Resolve(code);
            var numericCode = int.TryParse(code, CultureInfo.InvariantCulture, out var parsedCode) ? parsedCode : -1;
            var popInt = pop.HasValue ? (int)Math.Round(pop.Value, MidpointRounding.AwayFromZero) : (int?)null;
            days.Add(new WeatherDay(
                d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                numericCode,
                ConvertTemperature(high, scale),
                ConvertTemperature(low, scale),
                popInt,
                Condition: cond,
                Detail: details.GetValueOrDefault(d),
                HighObserved: highObserved,
                LowObserved: lowObserved));
        }

        if (days.Count == 0) throw new JsonException("No JMA forecast days available.");

        var currentTemp = ConvertTemperature(observation?.Temp, scale);
        var currentObservation = observation is { Temp: not null }
            ? new WeatherObservation(
                observation.Station?.KjName,
                observation.Station?.EnName,
                observation.ObservedAt.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture))
            : null;
        var obsCode = observation?.Station?.Code ?? fallbackObservationStationCode ?? resolved.ForecastStation;
        var attribution = new WeatherAttribution(
            publishingOffice,
            reportDatetimeText,
            $"https://www.jma.go.jp/bosai/forecast/#area_type=offices&area_code={resolved.Office}",
            string.IsNullOrWhiteSpace(obsCode) ? null : $"https://www.jma.go.jp/bosai/amedas/#amdno={obsCode}");

        var forecast = new WeatherForecast(
            location.Id,
            scale,
            "Asia/Tokyo",
            now.ToUniversalTime(),
            currentTemp,
            days[0].WeatherCode,
            days.ToArray(),
            Source: "jma",
            CurrentCondition: days[0].Condition,
            CurrentObservation: currentObservation,
            Attribution: attribution,
            Notice: null);
        if (!forecast.IsValid) throw new JsonException("Invalid JMA forecast.");
        return forecast;
    }

    internal static double? ConvertTemperature(double? celsius, string scale) =>
        celsius is { } value
            ? scale == "fahrenheit" ? value * 9.0 / 5.0 + 32.0 : value
            : null;

    private static string StripDiacritics(string input)
    {
        var decomposed = input.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                builder.Append(ch);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static DateTimeOffset ParseJstTime(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture).ToOffset(JstOffset);

    private static DateOnly DayOf(string text) =>
        DateOnly.FromDateTime(ParseJstTime(text).DateTime);

    private static double? ParseNumber(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var n) && double.IsFinite(n))
            return n;
        if (element.ValueKind == JsonValueKind.String)
        {
            var text = element.GetString();
            if (!string.IsNullOrWhiteSpace(text)
                && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                && double.IsFinite(parsed))
                return parsed;
        }
        return null;
    }

    private static double? ReadQualityZeroDouble(JsonElement entry, string propertyName)
    {
        if (!entry.TryGetProperty(propertyName, out var arr)
            || arr.ValueKind != JsonValueKind.Array
            || arr.GetArrayLength() < 2)
            return null;
        if (arr[1].ValueKind != JsonValueKind.Number || !arr[1].TryGetInt32(out var quality) || quality != 0)
            return null;
        if (arr[0].ValueKind != JsonValueKind.Number || !arr[0].TryGetDouble(out var value) || !double.IsFinite(value))
            return null;
        return value;
    }

    private static bool TryReadCoordinate(JsonElement item, string key, out double degrees)
    {
        degrees = 0;
        if (!item.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() < 2)
            return false;
        if (!arr[0].TryGetDouble(out var d) || !arr[1].TryGetDouble(out var m) || !double.IsFinite(d) || !double.IsFinite(m))
            return false;
        degrees = d + m / 60.0;
        return true;
    }

    private static JsonElement? FindArea(JsonElement series, string code)
    {
        if (!series.TryGetProperty("areas", out var areas) || areas.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var area in areas.EnumerateArray())
        {
            if (area.TryGetProperty("area", out var meta)
                && meta.TryGetProperty("code", out var areaCode)
                && areaCode.ValueKind == JsonValueKind.String
                && string.Equals(areaCode.GetString(), code, StringComparison.Ordinal))
                return area;
        }
        return null;
    }

    private static List<string> GetAreaCodes(JsonElement series)
    {
        var result = new List<string>();
        if (!series.TryGetProperty("areas", out var areas) || areas.ValueKind != JsonValueKind.Array)
            return result;
        foreach (var area in areas.EnumerateArray())
        {
            if (area.TryGetProperty("area", out var meta)
                && meta.TryGetProperty("code", out var areaCode)
                && areaCode.ValueKind == JsonValueKind.String)
            {
                var code = areaCode.GetString();
                if (!string.IsNullOrWhiteSpace(code)) result.Add(code);
            }
        }
        return result;
    }

    private static string? OptionalString(JsonElement item, string key) =>
        item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
