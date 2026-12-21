export function renderWeather(root, context) {
  let disposed = false;
  let revision = 0;
  const english = context.state.settings.language === "en";
  const text = (ja, en) => english ? en : ja;
  root.className = "hp-weather";
  root.setAttribute("aria-label", text("天気予報", "Weather forecast"));
  root.innerHTML = `<div class="hp-weather-content"></div><footer class="hp-weather-footer"><span role="status"></span><button type="button" data-retry></button><button type="button" data-credit>Open-Meteo</button><button type="button" data-amedas hidden></button></footer>`;
  const content = root.querySelector(".hp-weather-content");
  const status = root.querySelector("[role=status]");
  const retry = root.querySelector("[data-retry]");
  const credit = root.querySelector("[data-credit]");
  const amedas = root.querySelector("[data-amedas]");
  retry.textContent = text("更新", "Refresh");
  retry.onclick = () => void refresh(true);
  credit.onclick = () => void context.request("weather.openAttribution", { target: "forecast" }).catch(() => {});
  amedas.textContent = text("アメダス", "AMeDAS");
  amedas.onclick = () => void context.request("weather.openAttribution", { target: "observation" }).catch(() => {});
  updateAttribution(null);
  void refresh(false);

  async function refresh(force) {
    const requestRevision = ++revision;
    retry.disabled = true;
    status.textContent = text("天気を取得しています…", "Loading weather…");
    try {
      const state = await context.request("weather.getForecast", { force });
      if (disposed || requestRevision !== revision) return;
      content.replaceChildren();
      const forecast = state.forecast;
      const location = state.location;
      const region = context.state.weatherRegions?.find(item => item.id === location.legacyRegionID);
      const name = location.source === "currentLocation" ? text("現在地", "Current location")
        : region ? text(region.cityJapanese, region.cityEnglish) : location.name;
      updateAttribution(forecast);
      if (forecast?.days?.length >= 1 && forecast.days.length <= 8) {
        const todayDay = forecast.days[0];
        const todayCond = resolveCondition(forecast.currentCondition ?? todayDay.condition, forecast.currentWeatherCode, english);
        const unitSymbol = state.temperatureScale === "fahrenheit" ? "℉" : "℃";
        const today = document.createElement("div");
        today.className = "hp-weather-today";
        if (todayDay.detail) today.title = todayDay.detail;
        const tempNode = label(formatTemperature(forecast.currentTemperature, unitSymbol), "hp-weather-temperature");
        const obsTooltip = formatObservationTooltip(forecast.currentObservation, english);
        if (obsTooltip) tempNode.title = obsTooltip;
        const condNode = label(todayCond.title, "hp-weather-condition");
        condNode.title = todayDay.detail || todayCond.title;
        today.append(
          label(name, "hp-weather-location"),
          symbol(todayCond),
          tempNode,
          condNode,
          temperatures(todayDay, text),
          label(`☂ ${formatPop(todayDay.precipitationProbability)}`, "hp-weather-rain")
        );
        content.append(today);

        const upcoming = forecast.days.slice(1);
        if (upcoming.length > 0) {
          const week = document.createElement("div");
          week.className = "hp-weather-week";
          week.style.setProperty("--weather-week-days", String(upcoming.length));
          for (const [index, day] of upcoming.entries()) {
            const card = document.createElement("div");
            card.className = "hp-weather-day";
            card.style.setProperty("--weather-delay", `${index * 55 + 100}ms`);
            if (day.detail) card.title = day.detail;
            // Forecast dates belong to the selected location, not the computer's time zone.
            const date = new Date(`${day.date}T12:00:00Z`);
            const dayCond = resolveCondition(day.condition, day.weatherCode, english);
            card.append(
              label(new Intl.DateTimeFormat(english ? "en-US" : "ja-JP", { weekday: "short", timeZone: "UTC" }).format(date)),
              symbol(dayCond),
              temperatures(day, text),
              label(formatPop(day.precipitationProbability), "hp-weather-rain")
            );
            week.append(card);
          }
          content.append(week);
        }

        const parts = [];
        if (state.isStale) parts.push(text("保存済み予報を表示中", "Showing saved forecast"));
        else if (state.error === "cache_unavailable") parts.push(text("予報を保存できません", "Forecast could not be saved"));
        if (forecast.notice === "jma_unavailable")
          parts.push(text("気象庁から取得できないため、Open-Meteoの予報を表示しています", "JMA is unavailable, showing Open-Meteo"));
        status.textContent = parts.join(text("・", " · "));
        const fetchedLabel = new Date(forecast.fetchedAt).toLocaleString(english ? "en-US" : "ja-JP");
        status.title = status.textContent ? `${status.textContent}\n${fetchedLabel}` : fetchedLabel;
      } else {
        content.append(label(name, "hp-weather-location"));
        status.textContent = text("天気を取得できません。再試行してください。", "Weather unavailable. Please retry.");
        status.title = status.textContent;
      }
    } catch {
      if (!disposed && requestRevision === revision) {
        updateAttribution(null);
        status.textContent = text("天気を取得できません。再試行してください。", "Weather unavailable. Please retry.");
        status.title = status.textContent;
      }
    } finally {
      if (!disposed && requestRevision === revision) retry.disabled = false;
    }
  }

  function updateAttribution(forecast) {
    if (forecast?.source === "jma") {
      const attr = forecast.attribution;
      const creditText = text("出典：気象庁ホームページ（加工して作成）", "Source: JMA website (processed)");
      credit.textContent = creditText;
      const lines = [creditText];
      const officeTime = [attr?.publishingOffice, formatIsoDateTime(attr?.reportDatetime, english)].filter(Boolean).join(" ");
      if (officeTime) lines.push(officeTime);
      if (attr?.forecastUrl) lines.push(`${text("予報", "Forecast")}: ${attr.forecastUrl}`);
      if (attr?.observationUrl) lines.push(`${text("観測", "Observation")}: ${attr.observationUrl}`);
      credit.title = lines.join("\n");
      amedas.hidden = !attr?.observationUrl;
      amedas.title = attr?.observationUrl
        ? `${text("アメダス観測ページ", "AMeDAS observation page")}\n${attr.observationUrl}`
        : "";
    } else {
      credit.textContent = "Open-Meteo";
      credit.title = "https://open-meteo.com/";
      amedas.hidden = true;
      amedas.title = "";
    }
  }

  function symbol(value) {
    const node = label(value.symbol, "hp-weather-symbol");
    node.title = value.title;
    node.setAttribute("aria-label", value.title);
    return node;
  }

  return { refresh: () => refresh(false), dispose: () => { disposed = true; revision++; } };
}

function label(value, className = "") {
  const node = document.createElement("span");
  node.className = className;
  node.textContent = value;
  return node;
}

function formatTemperature(value, suffix) {
  return Number.isFinite(value) ? `${Math.round(value)}${suffix}` : "--";
}

function formatPop(value) {
  return Number.isFinite(value) ? `${Math.round(value)}%` : "--";
}

function temperatures(day, text) {
  const container = document.createElement("span");
  container.className = "hp-weather-range";
  const high = document.createElement("span");
  high.textContent = formatTemperature(day.highTemperature, "°");
  if (day.highObserved && Number.isFinite(day.highTemperature)) {
    high.className = "is-observed";
    high.title = text("アメダスの観測値（ここまでの最高）", "AMeDAS observation (high so far)");
  }
  const low = document.createElement("span");
  low.textContent = formatTemperature(day.lowTemperature, "°");
  if (day.lowObserved && Number.isFinite(day.lowTemperature)) {
    low.className = "is-observed";
    low.title = text("アメダスの観測値（ここまでの最低）", "AMeDAS observation (low so far)");
  }
  container.append(high, " / ", low);
  return container;
}

function formatClockTime(isoText) {
  if (typeof isoText !== "string") return "";
  const match = isoText.match(/T(\d{2}):(\d{2})/);
  return match ? `${Number(match[1])}:${match[2]}` : "";
}

function formatIsoDateTime(isoText, english) {
  if (typeof isoText !== "string") return "";
  const match = isoText.match(/^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/);
  if (!match) return isoText;
  const [, y, m, d, hh, mm] = match;
  return english ? `${y}-${m}-${d} ${Number(hh)}:${mm}` : `${Number(m)}/${Number(d)} ${Number(hh)}:${mm}`;
}

function formatObservationTooltip(obs, english) {
  if (!obs?.observedAt) return "";
  const time = formatClockTime(obs.observedAt);
  const station = english
    ? (obs.stationNameEnglish || obs.stationName || "")
    : (obs.stationName || obs.stationNameEnglish || "");
  if (english) {
    return station ? `AMeDAS ${station} ${time} observed`.trim() : `Observed ${time}`.trim();
  }
  return station ? `アメダス${station} ${time} 観測`.trim() : `${time} 観測`.trim();
}

function resolveCondition(cond, code, english) {
  if (cond && typeof cond.symbol === "string") {
    return {
      symbol: cond.symbol,
      title: english ? (cond.english || cond.japanese || "") : (cond.japanese || cond.english || "")
    };
  }
  return condition(code, english);
}

export function condition(code, english) {
  const value = code === 0 ? ["☀", "晴れ", "Clear"]
    : [1, 2].includes(code) ? ["🌤", "晴れ時々くもり", "Partly cloudy"]
    : code === 3 ? ["☁", "くもり", "Cloudy"]
    : [45, 48].includes(code) ? ["🌫", "霧", "Fog"]
    : [51, 53, 55].includes(code) ? ["🌦", "霧雨", "Drizzle"]
    : [56, 57, 66, 67].includes(code) ? ["🌧", "凍雨", "Freezing rain"]
    : [61, 63, 65].includes(code) ? ["🌧", "雨", "Rain"]
    : [71, 73, 75, 77, 85, 86].includes(code) ? ["❄", "雪", "Snow"]
    : [80, 81, 82].includes(code) ? ["🌦", "にわか雨", "Showers"]
    : [95, 96, 99].includes(code) ? ["⛈", "雷雨", "Thunderstorm"]
    : ["?", "天気不明", "Unknown"];
  return { symbol: value[0], title: value[english ? 2 : 1] };
}
