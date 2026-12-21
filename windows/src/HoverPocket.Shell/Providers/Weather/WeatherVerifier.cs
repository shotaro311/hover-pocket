using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HoverPocket.Shell.Bridge;
using HoverPocket.Shell.Configuration;

namespace HoverPocket.Shell.Providers.Weather;

internal static class WeatherVerifier
{
    public static async Task<int> RunAsync(Action<string> log)
    {
        var checks = 0;
        var jmaChecks = 0;
        void Check(bool value, string label, bool isJma = false)
        {
            if (!value) throw new InvalidOperationException(label);
            checks++;
            if (isJma) jmaChecks++;
        }

        var tempRoots = new List<string>();
        string CreateTempRoot()
        {
            var path = Path.Combine(Path.GetTempPath(), "HoverPocket", "WeatherVerify", Guid.NewGuid().ToString("N"));
            tempRoots.Add(path);
            return path;
        }

        try
        {
            // Existing Open-Meteo and core checks
            var tokyo = WeatherLocation.Default;
            var fukuoka = WeatherRegions.All.Single(region => region.Id == "40").Location;
            Check(WeatherRegions.All.Count == 47 && WeatherRegions.All.All(region => region.Location.IsValid), "47 valid prefectures");
            Check(tokyo.Id == "13" && tokyo.ResolveScale("automatic") == "celsius", "default Tokyo / Celsius");
            var us = tokyo with { Id = "geonames:5128581", Name = "New York", AdministrativeArea = "New York", Country = "United States", CountryCode = "US", Latitude = 40.71, Longitude = -74.01, TimezoneIdentifier = "America/New_York", Source = "search", LegacyRegionID = null };
            Check(us.ResolveScale("automatic") == "fahrenheit" && us.ResolveScale("celsius") == "celsius", "automatic and explicit units");
            Check(!(tokyo with { Latitude = double.NaN }).IsValid && !(tokyo with { Longitude = 181 }).IsValid, "invalid coordinates rejected");
            Check(WeatherService.ForecastUri(us, "fahrenheit").Query.Contains("timezone=auto&forecast_days=8&temperature_unit=fahrenheit"), "request contract");

            var openMeteoJson = OpenMeteoFixture();
            using (var document = JsonDocument.Parse(openMeteoJson))
            {
                var decoded = WeatherService.Decode(document.RootElement, us.Id, "celsius");
                Check(decoded.Days.Length == 8 && decoded.Days[0].Date == "2026-09-22" && decoded.CurrentTemperature == 25.5 && decoded.Source == "open-meteo", "8-day decode");
            }
            try
            {
                using var invalid = JsonDocument.Parse(openMeteoJson.Replace("25.5", "null"));
                WeatherService.Decode(invalid.RootElement, us.Id, "celsius");
                throw new Exception("null temperature accepted");
            }
            catch (InvalidOperationException) { checks++; }

            var root = CreateTempRoot();
            var handler = new FakeHandler(openMeteoJson);
            using (var client = new HttpClient(handler))
            {
                var service = new WeatherService(client, Path.Combine(root, "jma"));
                var store = new WeatherStore(root, service);
                var fresh = await store.LoadAsync(us, "celsius", false, default);
                Check(fresh is { Forecast: { Source: "open-meteo", Notice: null }, IsStale: false, Error: null }, "fresh Open-Meteo forecast");
                handler.Offline = true;
                var restored = await new WeatherStore(root, service).LoadAsync(us, "celsius", false, default);
                Check(restored.Forecast?.Days.Length == 8 && !restored.IsStale && handler.RequestCount == 1, "restart cache, no extra fetch");
                var stale = await store.LoadAsync(us, "celsius", true, default);
                Check(stale is { Forecast: not null, IsStale: true, Error: "unavailable" }, "offline cached warning");
                var otherUnit = await store.LoadAsync(us, "fahrenheit", true, default);
                Check(otherUnit.Forecast is null && otherUnit.Error == "unavailable", "unit cache separation");
                var otherLocation = await store.LoadAsync(us with { Latitude = 33.59 }, "celsius", true, default);
                Check(otherLocation.Forecast is null, "coordinate cache separation");
                foreach (var file in Directory.EnumerateFiles(root, "*.json")) await File.WriteAllTextAsync(file, "{broken");
                Check((await store.LoadAsync(us, "celsius", false, default)).Forecast is null, "corrupt cache fallback");
                handler.Offline = false;
                handler.Body = "{\"results\":[{\"id\":5128581,\"name\":\"New York\",\"latitude\":40.71,\"longitude\":-74.01,\"country_code\":\"US\",\"timezone\":\"America/New_York\"}]}";
                var results = await service.SearchAsync("New York", "en", default);
                Check(results.Single().Id == "geonames:5128581" && results[0].TimezoneIdentifier == "America/New_York", "worldwide location search");
                handler.Body = "{}";
                Check((await service.SearchAsync("99999", "ja", default)).Length == 0, "empty search");
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                try { await store.LoadAsync(us, "celsius", true, cancelled.Token); throw new Exception("cancel ignored"); }
                catch (OperationCanceledException) { checks++; }
            }

            var savedLocation = JsonSerializer.Deserialize<WeatherLocation>(JsonSerializer.Serialize(us, BridgeJson.Options), BridgeJson.Options);
            Check(savedLocation == us, "location schema roundtrip");
            Check(PanelSizeCatalog.All.Count == 4 && PanelSizeCatalog.Get(PanelSize.ExtraLarge).Id == "extraLarge", "XL geometry");

            // JMA 1: Weather codes table
            Check(JmaWeatherCodes.All.Count == 118, "JMA weather code count is 118", isJma: true);
            var c100 = JmaWeatherCodes.Resolve("100");
            Check(c100.Symbol == "☀" && c100.Japanese == "晴れ" && c100.English == "Clear", "JMA code 100", isJma: true);
            var c201 = JmaWeatherCodes.Resolve("201");
            Check(c201.Symbol == "⛅" && c201.Japanese == "くもり時々晴れ", "JMA code 201", isJma: true);
            var c313 = JmaWeatherCodes.Resolve("313");
            Check(c313.Symbol == "🌧" && c313.Japanese == "雨のちくもり", "JMA code 313", isJma: true);
            Check(JmaWeatherCodes.Resolve("361").Symbol == "🌨", "JMA code 361", isJma: true);
            Check(JmaWeatherCodes.Resolve("209").Symbol == "🌫", "JMA code 209", isJma: true);
            var cUnknown = JmaWeatherCodes.Resolve("999");
            Check(cUnknown.Symbol == "?" && cUnknown.Japanese == "天気不明" && cUnknown.English == "Unknown", "JMA unknown code fallback", isJma: true);

            // JMA 2: 47 prefectures + 55 border cities + Hachioji without prefecture
            var consts = LoadFixtureConstants();
            using (var regionMapDoc = JsonDocument.Parse(WeatherJmaFixtures.ExpectedRegionMapJson))
            {
                var entries = regionMapDoc.RootElement.EnumerateArray().ToArray();
                Check(entries.Length == 47, "expected region map has 47 entries", isJma: true);
                foreach (var entry in entries)
                {
                    var regionId = entry.GetProperty("regionId").GetString()!;
                    var region = WeatherRegions.All.Single(r => r.Id == regionId);
                    var resolved = JmaForecastParser.ResolveForecastArea(
                        consts, region.Latitude, region.Longitude, JmaForecastParser.ResolvePrefectureCode(region.Location));
                    Check(resolved is not null
                        && resolved.Office == entry.GetProperty("office").GetString()
                        && resolved.Class10 == entry.GetProperty("class10").GetString()
                        && resolved.ForecastStation == entry.GetProperty("station").GetString(),
                        $"JMA region map mismatch for {regionId}", isJma: true);
                }
            }

            using (var borderDoc = JsonDocument.Parse(WeatherJmaFixtures.ExpectedBorderCitiesJson))
            {
                var cities = borderDoc.RootElement.EnumerateArray().ToArray();
                Check(cities.Length == 55, "expected border cities has 55 entries", isJma: true);
                foreach (var city in cities)
                {
                    var cityName = city.GetProperty("city").GetString()!;
                    var pref = city.GetProperty("prefecture").GetString()!;
                    var lat = city.GetProperty("latitude").GetDouble();
                    var lon = city.GetProperty("longitude").GetDouble();
                    var resolved = JmaForecastParser.ResolveForecastArea(consts, lat, lon, pref);
                    Check(resolved is not null
                        && resolved.Office == city.GetProperty("office").GetString()
                        && resolved.Class10 == city.GetProperty("class10").GetString()
                        && resolved.ForecastStation == city.GetProperty("station").GetString(),
                        $"JMA border city mismatch for {cityName}", isJma: true);
                }
            }

            var hachiojiUnfiltered = JmaForecastParser.ResolveForecastArea(consts, 35.666, 139.316, prefecture: null);
            Check(hachiojiUnfiltered is not null && hachiojiUnfiltered.Office == "110000", "Hachioji without prefecture resolves to Saitama 110000", isJma: true);

            // JMA 2b: Prefecture name matching
            Check(JmaForecastParser.MatchPrefectureName("東京都") == "13", "prefecture match 東京都", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("東京") == "13", "prefecture match 東京", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("Tokyo") == "13", "prefecture match Tokyo", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("Hyōgo") == "28", "prefecture match Hyōgo", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("Kōchi") == "39", "prefecture match Kōchi", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("Ōita") == "44", "prefecture match Ōita", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("Osaka Prefecture") == "27", "prefecture match Osaka Prefecture", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("Tokyo-to") == "13", "prefecture match Tokyo-to", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("Kyoto") == "26", "prefecture match Kyoto (not Tokyo)", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("Seoul") is null, "prefecture match Seoul is null", isJma: true);
            Check(JmaForecastParser.MatchPrefectureName("") is null && JmaForecastParser.MatchPrefectureName(null) is null, "prefecture match empty is null", isJma: true);

            // JMA 3: 4 expected oracle outputs (parser + end-to-end)
            await VerifyJmaScenarioAsync(
                "fukuoka-0035",
                fukuoka,
                DateTimeOffset.Parse("2026-12-21T00:35:00+09:00", CultureInfo.InvariantCulture),
                "2026-12-21T00:30:00+09:00",
                WeatherJmaFixtures.ForecastFukuokaJson,
                WeatherJmaFixtures.PointFukuoka20261221_00Json,
                WeatherJmaFixtures.ExpectedFukuoka20261221T0035Json,
                "福岡管区気象台",
                "福岡",
                "Fukuoka",
                Check,
                CreateTempRoot);
            await VerifyJmaScenarioAsync(
                "fukuoka-2105",
                fukuoka,
                DateTimeOffset.Parse("2026-12-20T21:05:00+09:00", CultureInfo.InvariantCulture),
                "2026-12-20T21:00:00+09:00",
                WeatherJmaFixtures.ForecastFukuokaJson,
                WeatherJmaFixtures.PointFukuoka20261220_21Json,
                WeatherJmaFixtures.ExpectedFukuoka20261220T2105Json,
                "福岡管区気象台",
                "福岡",
                "Fukuoka",
                Check,
                CreateTempRoot);
            await VerifyJmaScenarioAsync(
                "fukuoka-2125",
                fukuoka,
                DateTimeOffset.Parse("2026-12-20T21:25:00+09:00", CultureInfo.InvariantCulture),
                "2026-12-20T21:20:00+09:00",
                WeatherJmaFixtures.ForecastFukuokaJson,
                WeatherJmaFixtures.PointFukuoka20261220_21Json,
                WeatherJmaFixtures.ExpectedFukuoka20261220T2125Json,
                "福岡管区気象台",
                "福岡",
                "Fukuoka",
                Check,
                CreateTempRoot);
            await VerifyJmaScenarioAsync(
                "tokyo-0035",
                tokyo,
                DateTimeOffset.Parse("2026-12-21T00:35:00+09:00", CultureInfo.InvariantCulture),
                "2026-12-21T00:30:00+09:00",
                WeatherJmaFixtures.ForecastTokyoJson,
                WeatherJmaFixtures.PointTokyo20261221_00Json,
                WeatherJmaFixtures.ExpectedTokyo20261221T0035Json,
                "気象庁",
                "東京",
                "Tokyo",
                Check,
                CreateTempRoot);
            await VerifyJmaScenarioAsync(
                "fukuoka-synthetic-0500",
                fukuoka,
                DateTimeOffset.Parse("2026-12-21T06:00:00+09:00", CultureInfo.InvariantCulture),
                "2026-12-21T00:30:00+09:00",
                WeatherJmaFixtures.ForecastFukuokaSynthetic20261221T0500Json,
                WeatherJmaFixtures.PointFukuoka20261221_00Json,
                WeatherJmaFixtures.ExpectedFukuokaSynthetic20261221T0500Json,
                "福岡管区気象台",
                "福岡",
                "Fukuoka",
                Check,
                CreateTempRoot);
            await VerifyJmaScenarioAsync(
                "fukuoka-synthetic-1100",
                fukuoka,
                DateTimeOffset.Parse("2026-12-21T12:00:00+09:00", CultureInfo.InvariantCulture),
                "2026-12-21T00:30:00+09:00",
                WeatherJmaFixtures.ForecastFukuokaSynthetic20261221T1100Json,
                WeatherJmaFixtures.PointFukuoka20261221_00Json,
                WeatherJmaFixtures.ExpectedFukuokaSynthetic20261221T1100Json,
                "福岡管区気象台",
                "福岡",
                "Fukuoka",
                Check,
                CreateTempRoot);
            await VerifyJmaScenarioAsync(
                "fukuoka-0512",
                fukuoka,
                DateTimeOffset.Parse("2026-12-21T05:12:00+09:00", CultureInfo.InvariantCulture),
                "2026-12-21T05:00:00+09:00",
                WeatherJmaFixtures.ForecastFukuoka20261221T0500Json,
                WeatherJmaFixtures.PointFukuoka20261221_03Json,
                WeatherJmaFixtures.ExpectedFukuoka20261221T0512Json,
                "福岡管区気象台",
                "福岡",
                "Fukuoka",
                Check,
                CreateTempRoot);
            await VerifyJmaScenarioAsync(
                "fukuoka-1112",
                fukuoka,
                DateTimeOffset.Parse("2026-12-21T11:12:00+09:00", CultureInfo.InvariantCulture),
                "2026-12-21T11:00:00+09:00",
                WeatherJmaFixtures.ForecastFukuoka20261221T1100Json,
                WeatherJmaFixtures.PointFukuoka20261221_09Json,
                WeatherJmaFixtures.ExpectedFukuoka20261221T1112Json,
                "福岡管区気象台",
                "福岡",
                "Fukuoka",
                Check,
                CreateTempRoot);

            // JMA 4: Fahrenheit conversion (Fukuoka 00:35 today high 12°C -> 53.6°F)
            using (var forecastDoc = JsonDocument.Parse(WeatherJmaFixtures.ForecastFukuokaJson))
            using (var pointDoc = JsonDocument.Parse(WeatherJmaFixtures.PointFukuoka20261221_00Json))
            {
                var now = DateTimeOffset.Parse("2026-12-21T00:35:00+09:00", CultureInfo.InvariantCulture);
                var station = consts.AmedasTable["82182"];
                var fForecast = JmaForecastParser.BuildForecast(consts, forecastDoc.RootElement, fukuoka, "fahrenheit", now, [pointDoc.RootElement], station);
                Check(fForecast.Days[0].HighTemperature is { } fHigh && Math.Abs(fHigh - 53.6) < 1e-6, "Fahrenheit conversion 12C -> 53.6F", isJma: true);
                Check(fForecast.Days[0].LowTemperature is { } fLow && Math.Abs(fLow - 46.4) < 1e-6, "Fahrenheit conversion 8C -> 46.4F", isJma: true);
                Check(fForecast.CurrentTemperature is { } fCur && Math.Abs(fCur - 48.92) < 1e-6, "Fahrenheit conversion current 9.4C -> 48.92F", isJma: true);
            }

            // JMA 5: Routing (JP -> JMA, US -> Open-Meteo without JMA request, null+Fukuoka -> JMA, null+Seoul -> Open-Meteo no notice)
            {
                var now = DateTimeOffset.Parse("2026-12-21T00:35:00+09:00", CultureInfo.InvariantCulture);
                var jmaHandler = new RoutingFakeHandler("2026-12-21T00:30:00+09:00", openMeteoJson);
                using var client = new HttpClient(jmaHandler);
                var service = new WeatherService(client, Path.Combine(CreateTempRoot(), "jma"), () => now);

                var usForecast = await service.FetchAsync(us, "fahrenheit", default);
                Check(usForecast.Source == "open-meteo" && usForecast.Notice is null
                    && !jmaHandler.RequestedUris.Any(u => u.Host == "www.jma.go.jp"),
                    "US routes to Open-Meteo with zero JMA requests", isJma: true);

                var jpForecast = await service.FetchAsync(fukuoka, "celsius", default);
                Check(jpForecast.Source == "jma" && jpForecast.Notice is null, "JP routes to JMA", isJma: true);

                var currentFukuoka = new WeatherLocation("current:33.59,130.40", "", null, null, null, 33.59, 130.40, null, "currentLocation");
                var curJpForecast = await service.FetchAsync(currentFukuoka, "celsius", default);
                Check(curJpForecast.Source == "jma" && curJpForecast.Notice is null && curJpForecast.Days[0].Date == "2026-12-21",
                    "currentLocation in Fukuoka routes to JMA", isJma: true);

                var currentSeoul = new WeatherLocation("current:37.57,126.98", "", null, null, null, 37.57, 126.98, null, "currentLocation");
                var curSeoulForecast = await service.FetchAsync(currentSeoul, "celsius", default);
                Check(curSeoulForecast.Source == "open-meteo" && curSeoulForecast.Notice is null,
                    "currentLocation in Seoul routes to Open-Meteo without notice", isJma: true);
            }

            // JMA 6: Fallback to Open-Meteo on JMA HTTP 500 or broken JSON
            {
                var now = DateTimeOffset.Parse("2026-12-21T00:35:00+09:00", CultureInfo.InvariantCulture);
                var http500Handler = new RoutingFakeHandler("2026-12-21T00:30:00+09:00", openMeteoJson) { ForecastStatusOverride = HttpStatusCode.InternalServerError };
                using (var client = new HttpClient(http500Handler))
                {
                    var service = new WeatherService(client, Path.Combine(CreateTempRoot(), "jma"), () => now);
                    var fallback = await service.FetchAsync(fukuoka, "celsius", default);
                    Check(fallback.Source == "open-meteo" && fallback.Notice == "jma_unavailable" && fallback.IsValid,
                        "JMA HTTP 500 falls back to Open-Meteo with jma_unavailable", isJma: true);
                }

                var brokenJsonHandler = new RoutingFakeHandler("2026-12-21T00:30:00+09:00", openMeteoJson) { ForecastBodyOverride = "{broken" };
                using (var client = new HttpClient(brokenJsonHandler))
                {
                    var service = new WeatherService(client, Path.Combine(CreateTempRoot(), "jma"), () => now);
                    var fallback = await service.FetchAsync(fukuoka, "celsius", default);
                    Check(fallback.Source == "open-meteo" && fallback.Notice == "jma_unavailable" && fallback.IsValid,
                        "JMA broken JSON falls back to Open-Meteo with jma_unavailable", isJma: true);
                }

                var nullTimeDefineBody = WeatherJmaFixtures.ForecastFukuokaJson.Replace(
                    "\"timeDefines\":[\"2026-12-20T17:00:00+09:00\",",
                    "\"timeDefines\":[null,",
                    StringComparison.Ordinal);
                var nullTimeDefineHandler = new RoutingFakeHandler("2026-12-21T00:30:00+09:00", openMeteoJson) { ForecastBodyOverride = nullTimeDefineBody };
                using (var client = new HttpClient(nullTimeDefineHandler))
                {
                    var service = new WeatherService(client, Path.Combine(CreateTempRoot(), "jma"), () => now);
                    var fallback = await service.FetchAsync(fukuoka, "celsius", default);
                    Check(fallback.Source == "open-meteo" && fallback.Notice == "jma_unavailable" && fallback.IsValid,
                        "JMA null timeDefines entry falls back to Open-Meteo with jma_unavailable", isJma: true);
                }
            }

            // JMA 7: AMeDAS 404 keeps JMA forecast with null currentTemperature and valid model
            {
                var now = DateTimeOffset.Parse("2026-12-21T00:35:00+09:00", CultureInfo.InvariantCulture);
                var noAmedasHandler = new RoutingFakeHandler("2026-12-21T00:30:00+09:00", openMeteoJson) { AmedasNotFound = true };
                using (var client = new HttpClient(noAmedasHandler))
                {
                    var service = new WeatherService(client, Path.Combine(CreateTempRoot(), "jma"), () => now);
                    var forecast = await service.FetchAsync(fukuoka, "celsius", default);
                    Check(forecast.Source == "jma" && forecast.Notice is null && forecast.CurrentTemperature is null
                        && forecast.CurrentObservation is null && forecast.IsValid && forecast.Days.Length == 7,
                        "AMeDAS latest_time 404 keeps JMA forecast with null current temp", isJma: true);
                }

                var noPointHandler = new RoutingFakeHandler("2026-12-21T00:30:00+09:00", openMeteoJson) { AmedasPointNotFound = true };
                using (var client = new HttpClient(noPointHandler))
                {
                    var service = new WeatherService(client, Path.Combine(CreateTempRoot(), "jma"), () => now);
                    var forecast = await service.FetchAsync(fukuoka, "celsius", default);
                    var pointRequests = noPointHandler.RequestedUris.Count(u => u.AbsoluteUri.Contains("/amedas/data/point/", StringComparison.Ordinal));
                    Check(forecast.Source == "jma" && forecast.Notice is null && forecast.CurrentTemperature is null
                        && forecast.CurrentObservation is null && forecast.IsValid && pointRequests == 3,
                        "AMeDAS point 404 retries 3 nearest stations and keeps JMA forecast", isJma: true);
                }
            }

            // JMA 8: Exact request URLs and 7-day consts cache (no refetch on 2nd forced load)
            {
                var now = DateTimeOffset.Parse("2026-12-21T00:35:00+09:00", CultureInfo.InvariantCulture);
                var jmaRoot = CreateTempRoot();
                var constsDir = Path.Combine(jmaRoot, "jma");
                var traceHandler = new RoutingFakeHandler("2026-12-21T00:30:00+09:00", openMeteoJson);
                using var client = new HttpClient(traceHandler);
                var service = new WeatherService(client, constsDir, () => now);
                var store = new WeatherStore(jmaRoot, service, () => now);

                var first = await store.LoadAsync(fukuoka, "celsius", false, default);
                Check(first.Forecast is { Source: "jma" }, "JMA traced first load", isJma: true);
                var firstUrls = traceHandler.RequestedUris.Select(u => u.AbsoluteUri).ToArray();
                Check(firstUrls.Contains("https://www.jma.go.jp/bosai/forecast/data/forecast/400000.json"), "fetched forecast/400000.json", isJma: true);
                Check(firstUrls.Contains("https://www.jma.go.jp/bosai/amedas/data/latest_time.txt"), "fetched latest_time.txt", isJma: true);
                Check(firstUrls.Contains("https://www.jma.go.jp/bosai/amedas/data/point/82182/20261221_00.json"), "fetched point/82182/20261221_00.json", isJma: true);
                Check(firstUrls.Count(IsConstUrl) == 4, "fetched all 4 const tables on first call", isJma: true);

                var beforeSecond = traceHandler.RequestedUris.Count;
                var second = await store.LoadAsync(fukuoka, "celsius", true, default);
                Check(second.Forecast is { Source: "jma" }, "JMA traced forced reload", isJma: true);
                var secondUrls = traceHandler.RequestedUris.Skip(beforeSecond).Select(u => u.AbsoluteUri).ToArray();
                Check(!secondUrls.Any(IsConstUrl), "consts are not refetched on forced reload", isJma: true);
                Check(secondUrls.Contains("https://www.jma.go.jp/bosai/forecast/data/forecast/400000.json"), "forced reload fetches forecast", isJma: true);

                // Also verify a fresh WeatherService instance reuses the persisted 7-day consts on disk
                var beforeRestart = traceHandler.RequestedUris.Count;
                var freshService = new WeatherService(client, constsDir, () => now.AddDays(3));
                var afterRestart = await freshService.FetchAsync(fukuoka, "celsius", default);
                Check(afterRestart.Source == "jma" && !traceHandler.RequestedUris.Skip(beforeRestart).Select(u => u.AbsoluteUri).Any(IsConstUrl),
                    "disk consts cache survives service restart within 7 days", isJma: true);
            }

            // JMA 9: Cache round-trip preserves JMA metadata and ignores v1 cache keys + attribution URL allowlist
            {
                var now = DateTimeOffset.Parse("2026-12-21T00:35:00+09:00", CultureInfo.InvariantCulture);
                var cacheRoot = CreateTempRoot();
                var cacheHandler = new RoutingFakeHandler("2026-12-21T00:30:00+09:00", openMeteoJson);
                using var client = new HttpClient(cacheHandler);
                var service = new WeatherService(client, Path.Combine(cacheRoot, "jma"), () => now);
                var store = new WeatherStore(cacheRoot, service, () => now);

                // Write a legacy v1 cache entry (no version field in key) for Fukuoka
                Directory.CreateDirectory(cacheRoot);
                var v1Identity = JsonSerializer.Serialize(new { fukuoka.Id, fukuoka.Latitude, fukuoka.Longitude, scale = "celsius" });
                var v1Key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(v1Identity)));
                var v1Path = Path.Combine(cacheRoot, v1Key + ".json");
                using (var doc = JsonDocument.Parse(openMeteoJson))
                {
                    var v1Forecast = WeatherService.Decode(doc.RootElement, fukuoka.Id, "celsius", now);
                    await File.WriteAllTextAsync(v1Path, JsonSerializer.Serialize(v1Forecast, BridgeJson.Options));
                }

                // Store must ignore v1 cache and fetch JMA
                var loaded = await store.LoadAsync(fukuoka, "celsius", false, default);
                Check(loaded.Forecast is { Source: "jma", CurrentObservation: { StationName: "福岡", ObservedAt: "2026-12-21T00:30:00+09:00" }, Attribution: { PublishingOffice: "福岡管区気象台" } },
                    "v1 cache ignored and JMA fetched", isJma: true);

                // Reload offline from a new WeatherStore and verify JMA fields persist
                cacheHandler.Offline = true;
                var reloaded = await new WeatherStore(cacheRoot, service, () => now.AddMinutes(5)).LoadAsync(fukuoka, "celsius", false, default);
                Check(reloaded.Forecast is { Source: "jma", CurrentTemperature: 9.4, Days.Length: 7 }
                    && !reloaded.IsStale
                    && reloaded.Forecast.Attribution?.ForecastUrl == "https://www.jma.go.jp/bosai/forecast/#area_type=offices&area_code=400000"
                    && reloaded.Forecast.Attribution?.ObservationUrl == "https://www.jma.go.jp/bosai/amedas/#amdno=82182"
                    && reloaded.Forecast.CurrentObservation?.StationName == "福岡",
                    "JMA cache roundtrip preserves source, observation, and attribution", isJma: true);

                // Attribution URL allowlist
                Check(WeatherService.ResolveAttributionUrl(reloaded.Forecast, "forecast") == "https://www.jma.go.jp/bosai/forecast/#area_type=offices&area_code=400000", "openAttribution forecast URL", isJma: true);
                Check(WeatherService.ResolveAttributionUrl(reloaded.Forecast, "observation") == "https://www.jma.go.jp/bosai/amedas/#amdno=82182", "openAttribution observation URL", isJma: true);
                Check(WeatherService.ResolveAttributionUrl(null, "forecast") == "https://open-meteo.com/", "openAttribution Open-Meteo default", isJma: true);
                var reloadedForecast = reloaded.Forecast!;
                var tampered = reloadedForecast with { Attribution = new WeatherAttribution("X", null, "https://evil.example/bosai/", null) };
                try
                {
                    WeatherService.ResolveAttributionUrl(tampered, "forecast");
                    throw new Exception("tampered attribution URL accepted");
                }
                catch (InvalidOperationException) { checks++; jmaChecks++; }
            }

            log($"PASS weather verify: {checks} checks (jma: {jmaChecks}; forecast, codes, areas, parser, routing, fallback, amedas, cache, attribution, offline, cancellation, search, XL)");
            return 0;
        }
        catch (Exception error)
        {
            log($"FAIL weather verify after {checks} checks (jma: {jmaChecks}): {error.GetType().Name}: {error.Message}");
            return 1;
        }
        finally
        {
            foreach (var dir in tempRoots)
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch { /* ignore cleanup failure */ }
            }
        }
    }

    private static async Task VerifyJmaScenarioAsync(
        string name,
        WeatherLocation location,
        DateTimeOffset now,
        string latestTimeText,
        string forecastJson,
        string pointJson,
        string expectedJson,
        string expectedOfficeName,
        string expectedStationJa,
        string expectedStationEn,
        Action<bool, string, bool> check,
        Func<string> createTempRoot)
    {
        var handler = new RoutingFakeHandler(latestTimeText, OpenMeteoFixture()) { ForecastBodyOverride = forecastJson };
        using var client = new HttpClient(handler);
        var service = new WeatherService(client, Path.Combine(createTempRoot(), "jma"), () => now);
        var actual = await service.FetchAsync(location, "celsius", default);

        using var expectedDoc = JsonDocument.Parse(expectedJson);
        var exp = expectedDoc.RootElement;
        var office = exp.GetProperty("office").GetString()!;
        var station = exp.GetProperty("forecastStation").GetString()!;

        check(actual.IsValid && actual.Source == "jma" && actual.Notice is null, $"{name}: valid JMA forecast", true);
        check(actual.Attribution?.PublishingOffice == expectedOfficeName
            && actual.Attribution.ReportDatetime == exp.GetProperty("reportDatetime").GetString()
            && actual.Attribution.ForecastUrl == $"https://www.jma.go.jp/bosai/forecast/#area_type=offices&area_code={office}"
            && actual.Attribution.ObservationUrl == $"https://www.jma.go.jp/bosai/amedas/#amdno={station}",
            $"{name}: attribution matches", true);

        var expCurrent = exp.GetProperty("current");
        check(actual.CurrentTemperature is { } curTemp
            && Math.Abs(curTemp - expCurrent.GetProperty("temp").GetDouble()) < 1e-6
            && actual.CurrentObservation is { } curObs
            && curObs.ObservedAt == expCurrent.GetProperty("observedAt").GetString()
            && curObs.StationName == expectedStationJa
            && curObs.StationNameEnglish == expectedStationEn,
            $"{name}: current temperature and observation match", true);

        var expDays = exp.GetProperty("days").EnumerateArray().ToArray();
        check(actual.Days.Length == expDays.Length, $"{name}: day count {actual.Days.Length} == {expDays.Length}", true);
        for (var i = 0; i < expDays.Length; i++)
        {
            var ed = expDays[i];
            var ad = actual.Days[i];
            var expCode = ed.GetProperty("code").GetString()!;
            var expDetail = ed.GetProperty("detail").ValueKind == JsonValueKind.String ? ed.GetProperty("detail").GetString() : null;
            int? expPop = ed.GetProperty("pop").ValueKind == JsonValueKind.Number ? (int)Math.Round(ed.GetProperty("pop").GetDouble()) : null;
            double? expHigh = ed.GetProperty("high").ValueKind == JsonValueKind.Number ? ed.GetProperty("high").GetDouble() : null;
            double? expLow = ed.GetProperty("low").ValueKind == JsonValueKind.Number ? ed.GetProperty("low").GetDouble() : null;
            var expHighObs = ed.GetProperty("highSource").GetString() == "observed";
            var expLowObs = ed.GetProperty("lowSource").GetString() == "observed";

            check(ad.Date == ed.GetProperty("date").GetString()
                && ad.WeatherCode == int.Parse(expCode, CultureInfo.InvariantCulture)
                && ad.Condition == JmaWeatherCodes.Resolve(expCode)
                && ad.Detail == expDetail
                && ad.PrecipitationProbability == expPop
                && NearlyEqual(ad.HighTemperature, expHigh)
                && NearlyEqual(ad.LowTemperature, expLow)
                && ad.HighObserved == expHighObs
                && ad.LowObserved == expLowObs,
                $"{name}: day[{i}] ({ad.Date}) matches oracle", true);
        }

        // Also verify pure parser directly without HttpClient
        var consts = LoadFixtureConstants();
        using var fDoc = JsonDocument.Parse(forecastJson);
        using var pDoc = JsonDocument.Parse(pointJson);
        var parsed = JmaForecastParser.BuildForecast(consts, fDoc.RootElement, location, "celsius", now, [pDoc.RootElement], consts.AmedasTable[station]);
        check(parsed.Days.Length == actual.Days.Length
            && NearlyEqual(parsed.CurrentTemperature, actual.CurrentTemperature)
            && parsed.CurrentObservation?.ObservedAt == actual.CurrentObservation?.ObservedAt,
            $"{name}: pure parser matches WeatherService result", true);
    }

    private static bool NearlyEqual(double? a, double? b) =>
        a is null && b is null || (a is { } av && b is { } bv && Math.Abs(av - bv) < 1e-6);

    private static bool IsConstUrl(string url) =>
        url.Contains("/const/", StringComparison.Ordinal);

    private static JmaConstants LoadFixtureConstants()
    {
        using var fa = JsonDocument.Parse(WeatherJmaFixtures.ForecastAreaJson);
        using var wa05 = JsonDocument.Parse(WeatherJmaFixtures.WeekArea05Json);
        using var wa = JsonDocument.Parse(WeatherJmaFixtures.WeekAreaJson);
        using var at = JsonDocument.Parse(WeatherJmaFixtures.AmedasTableJson);
        return JmaForecastParser.ParseConstants(fa.RootElement, wa05.RootElement, wa.RootElement, at.RootElement);
    }

    private static string OpenMeteoFixture() => JsonSerializer.Serialize(new
    {
        timezone = "America/New_York",
        current = new { temperature_2m = 25.5, weather_code = 2 },
        daily = new
        {
            time = Enumerable.Range(0, 8).Select(day => new DateOnly(2026, 9, 22).AddDays(day).ToString("yyyy-MM-dd")).ToArray(),
            weather_code = new[] { 2, 0, 3, 61, 71, 95, 45, 80 },
            temperature_2m_max = Enumerable.Repeat(28.0, 8).ToArray(),
            temperature_2m_min = Enumerable.Repeat(20.0, 8).ToArray(),
            precipitation_probability_max = Enumerable.Repeat(30, 8).ToArray()
        }
    });

    private sealed class FakeHandler(string body) : HttpMessageHandler
    {
        public string Body { get; set; } = body;
        public bool Offline { get; set; }
        public int RequestCount { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            RequestCount++;
            if (Offline) throw new HttpRequestException("Fixture offline");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body) });
        }
    }

    private sealed class RoutingFakeHandler(string latestTimeText, string openMeteoBody) : HttpMessageHandler
    {
        public bool Offline { get; set; }
        public bool AmedasNotFound { get; set; }
        public bool AmedasPointNotFound { get; set; }
        public HttpStatusCode? ForecastStatusOverride { get; set; }
        public string? ForecastBodyOverride { get; set; }
        public List<Uri> RequestedUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var uri = request.RequestUri ?? throw new InvalidOperationException("Missing request URI.");
            RequestedUris.Add(uri);
            if (Offline) throw new HttpRequestException("Fixture offline");

            var url = uri.AbsoluteUri;
            if (url.StartsWith("https://api.open-meteo.com/", StringComparison.Ordinal))
                return Ok(openMeteoBody);
            if (url == "https://www.jma.go.jp/bosai/forecast/const/forecast_area.json")
                return Ok(WeatherJmaFixtures.ForecastAreaJson);
            if (url == "https://www.jma.go.jp/bosai/forecast/const/week_area05.json")
                return Ok(WeatherJmaFixtures.WeekArea05Json);
            if (url == "https://www.jma.go.jp/bosai/forecast/const/week_area.json")
                return Ok(WeatherJmaFixtures.WeekAreaJson);
            if (url == "https://www.jma.go.jp/bosai/amedas/const/amedastable.json")
                return Ok(WeatherJmaFixtures.AmedasTableJson);
            if (url.StartsWith("https://www.jma.go.jp/bosai/forecast/data/forecast/", StringComparison.Ordinal))
            {
                if (ForecastStatusOverride is { } status)
                    return Task.FromResult(new HttpResponseMessage(status));
                if (ForecastBodyOverride is not null)
                    return Ok(ForecastBodyOverride);
                if (url.EndsWith("/400000.json", StringComparison.Ordinal))
                    return Ok(WeatherJmaFixtures.ForecastFukuokaJson);
                if (url.EndsWith("/130000.json", StringComparison.Ordinal))
                    return Ok(WeatherJmaFixtures.ForecastTokyoJson);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }
            if (url == "https://www.jma.go.jp/bosai/amedas/data/latest_time.txt")
            {
                if (AmedasNotFound) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                return Ok(latestTimeText);
            }
            if (url.StartsWith("https://www.jma.go.jp/bosai/amedas/data/point/", StringComparison.Ordinal))
            {
                if (AmedasNotFound || AmedasPointNotFound) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                if (url.EndsWith("/82182/20261221_00.json", StringComparison.Ordinal))
                    return Ok(WeatherJmaFixtures.PointFukuoka20261221_00Json);
                if (url.EndsWith("/82182/20261220_21.json", StringComparison.Ordinal))
                    return Ok(WeatherJmaFixtures.PointFukuoka20261220_21Json);
                if (url.EndsWith("/82182/20261221_03.json", StringComparison.Ordinal))
                    return Ok(WeatherJmaFixtures.PointFukuoka20261221_03Json);
                if (url.EndsWith("/82182/20261221_09.json", StringComparison.Ordinal))
                    return Ok(WeatherJmaFixtures.PointFukuoka20261221_09Json);
                if (url.EndsWith("/44132/20261221_00.json", StringComparison.Ordinal))
                    return Ok(WeatherJmaFixtures.PointTokyo20261221_00Json);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }
            throw new InvalidOperationException($"Unexpected fixture URL: {url}");
        }

        private static Task<HttpResponseMessage> Ok(string body) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
