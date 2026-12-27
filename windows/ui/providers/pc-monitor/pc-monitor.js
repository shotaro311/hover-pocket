import { on } from "../../js/bridge.js";

const BYTES_PER_GIB = 1024 ** 3;
const DEFAULT_INTERVAL_MS = 1000;
const HIGH_USAGE_THRESHOLD = 90;

function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

function clampPercent(value) {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(100, value));
}

function formatGiB(bytes) {
  return (bytes / BYTES_PER_GIB).toFixed(1);
}

function formatCapacity(bytes) {
  const gib = bytes / BYTES_PER_GIB;
  return gib >= 1024
    ? { value: (gib / 1024).toFixed(1), unit: "TiB" }
    : { value: gib.toFixed(gib < 10 ? 1 : 0), unit: "GiB" };
}

function shortGpuName(name) {
  const raw = String(name ?? "").trim();
  const cleaned = raw
    .replace(/^NVIDIA\s+/i, "")
    .replace(/^GeForce\s+/i, "")
    .trim();
  return cleaned || raw || "GPU";
}

function createMetricRow(labelText, withMeter = true) {
  const row = el("div", "hp-pcmon-row");
  const head = el("div", "hp-pcmon-row-head");
  const label = el("span", "hp-pcmon-label", labelText);
  const value = el("span", "hp-pcmon-value");
  head.append(label, value);
  row.append(head);

  let bar = null;
  let fill = null;
  if (withMeter) {
    bar = el("div", "hp-pcmon-bar");
    bar.setAttribute("role", "meter");
    bar.setAttribute("aria-valuemin", "0");
    bar.setAttribute("aria-valuemax", "100");
    bar.setAttribute("aria-valuenow", "0");
    bar.setAttribute("aria-label", labelText);
    fill = el("span", "hp-pcmon-fill");
    bar.append(fill);
    row.append(bar);
  }

  return { row, label, value, bar, fill };
}

function setMetricBar(metric, percent) {
  if (!metric.bar || !metric.fill) return;
  if (percent === null || !Number.isFinite(percent)) {
    metric.bar.hidden = true;
    metric.row.classList.remove("is-high");
    return;
  }
  const clamped = clampPercent(percent);
  metric.bar.hidden = false;
  metric.bar.setAttribute("aria-valuenow", String(Math.round(clamped)));
  metric.fill.style.width = `${clamped.toFixed(1)}%`;
  metric.row.classList.toggle("is-high", clamped >= HIGH_USAGE_THRESHOLD);
}

export function renderPcMonitorProvider({ container, state, request }) {
  const english = state?.settings?.language === "en";
  const tx = (ja, en) => (english ? en : ja);
  const timeFormat = new Intl.DateTimeFormat(english ? "en-US" : "ja-JP", {
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hourCycle: "h23",
  });

  const root = el("div", "hp-pcmon");
  const body = el("div", "hp-pcmon-body");
  const loading = el("p", "hp-pcmon-loading", tx("測定中…", "Measuring…"));
  const grid = el("div", "hp-pcmon-grid");
  grid.hidden = true;

  // Total power card
  const totalCard = el("article", "hp-pcmon-card hp-pcmon-card-total");
  totalCard.hidden = true;
  const totalTitle = el("h3", "hp-pcmon-card-title");
  const totalReading = el("div", "hp-pcmon-total-reading");
  const totalApprox = el("span", "hp-pcmon-total-unit", tx("約", "≈"));
  const totalNumber = el("span", "hp-pcmon-total-number");
  const totalUnit = el("span", "hp-pcmon-total-unit", "W");
  totalReading.append(totalApprox, totalNumber, totalUnit);
  const totalBreakdown = el("p", "hp-pcmon-breakdown");
  const totalDisclaimer = el("p", "hp-pcmon-disclaimer");
  const measuredDisclaimer = tx(
    "コンセントで測る電力ではありません（マザーボード・メモリ・ストレージ・ファン・電源の損失を含みません）",
    "Not wall outlet power (excludes motherboard, memory, storage, fans, and PSU losses).",
  );
  const totalLead = el("div", "hp-pcmon-total-lead");
  const totalNotes = el("div", "hp-pcmon-total-notes");
  totalLead.append(totalTitle, totalReading);
  totalNotes.append(totalBreakdown, totalDisclaimer);
  totalCard.append(totalLead, totalNotes);

  // System card
  const systemCard = el("article", "hp-pcmon-card");
  const systemTitle = el("h3", "hp-pcmon-card-title", tx("CPU・メモリ", "CPU & memory"));
  const cpuUsageRow = createMetricRow(tx("CPU使用率", "CPU usage"), true);
  const memoryRow = createMetricRow(tx("メモリ", "Memory"), true);
  memoryRow.row.dataset.pcmonMemory = "";
  memoryRow.row.hidden = true;
  const cpuPowerRow = createMetricRow(tx("CPUの電力", "CPU power"), false);
  cpuPowerRow.row.hidden = true;
  systemCard.append(systemTitle, cpuUsageRow.row, memoryRow.row, cpuPowerRow.row);

  // No-NVIDIA-GPU message
  const noGpuNote = el(
    "p",
    "hp-pcmon-note-card",
    tx("GPUはNVIDIA製だけを表示します", "Only NVIDIA GPUs are shown."),
  );
  noGpuNote.hidden = true;

  const storageCard = el("article", "hp-pcmon-card hp-pcmon-card-storage");
  const storageGrid = el("div", "hp-pcmon-storage-grid");
  storageCard.hidden = true;
  storageCard.append(el("h3", "hp-pcmon-card-title", tx("ストレージ（空き / 全体）", "Storage (free / total)")), storageGrid);
  let driveRows = [];

  grid.append(totalCard, systemCard, noGpuNote, storageCard);
  body.append(loading, grid);

  // Footer
  const footer = el("footer", "hp-pcmon-footer");
  const updatedEl = el("span", "hp-pcmon-updated");
  const errorEl = el("span", "hp-pcmon-error");
  errorEl.setAttribute("role", "status");
  errorEl.hidden = true;
  footer.append(updatedEl, errorEl);

  root.append(body, footer);
  container.append(root);

  /** @type {Array<{ card: HTMLElement, title: HTMLElement, badge: HTMLElement, usageRow: any, powerRow: any, vramRow: any }>} */
  let gpuCards = [];
  let lastColumns = 0;
  let hasSample = false;
  let disposed = false;
  let paused = false;
  let inFlight = false;
  let timerId = 0;
  let resumeToken = 0;

  function clearTimer() {
    if (timerId) {
      window.clearTimeout(timerId);
      timerId = 0;
    }
  }

  function scheduleNext(intervalMs) {
    clearTimer();
    if (disposed || paused || document.hidden) return;
    const delay = Number.isFinite(intervalMs) && intervalMs >= 250 ? intervalMs : DEFAULT_INTERVAL_MS;
    timerId = window.setTimeout(() => {
      timerId = 0;
      void pollOnce();
    }, delay);
  }

  function setGridColumns(count) {
    if (lastColumns === count) return;
    lastColumns = count;
    grid.style.setProperty("--pcmon-columns", String(count));
  }

  function ensureGpuCards(count) {
    if (gpuCards.length === count) return;
    for (const entry of gpuCards) {
      entry.card.remove();
    }
    gpuCards = [];
    for (let i = 0; i < count; i += 1) {
      const card = el("article", "hp-pcmon-card");
      const heading = el("div", "hp-pcmon-gpu-heading");
      const title = el("h3", "hp-pcmon-card-title");
      const badge = el("span", "hp-pcmon-main", tx("メイン", "Main"));
      badge.title = tx("メインディスプレイに出力しているGPU", "GPU driving the main display");
      badge.setAttribute("role", "img");
      badge.setAttribute("aria-label", badge.title);
      heading.append(title, badge);
      const usageRow = createMetricRow(tx("GPU使用率", "GPU usage"), true);
      const powerRow = createMetricRow(tx("電力", "Power"), true);
      const vramRow = createMetricRow("VRAM", true);
      card.append(heading, usageRow.row, powerRow.row, vramRow.row);
      grid.insertBefore(card, noGpuNote);
      gpuCards.push({ card, title, badge, usageRow, powerRow, vramRow });
    }
  }

  function updateStorage(drives) {
    storageCard.hidden = drives.length === 0;
    if (driveRows.length !== drives.length || drives.some((drive, i) => drive.name !== driveRows[i].label.textContent)) {
      driveRows = drives.map(({ name }) => {
        const metric = createMetricRow(name);
        metric.bar.setAttribute("aria-label", tx(`${name} の使用量`, `${name} used`));
        return metric;
      });
      storageGrid.replaceChildren(...driveRows.map((metric) => metric.row));
    }

    drives.forEach(({ name, label, freeBytes, totalBytes }, i) => {
      const metric = driveRows[i];
      if (label) metric.row.title = `${name} ${label}`;
      else metric.row.removeAttribute("title");
      const free = formatCapacity(freeBytes);
      const total = formatCapacity(totalBytes);
      const freeText = free.unit === total.unit ? free.value : `${free.value} ${free.unit}`;
      metric.value.textContent = `${freeText} / ${total.value} ${total.unit}`;
      setMetricBar(metric, ((totalBytes - freeBytes) / totalBytes) * 100);
    });
  }

  function applySample(sample) {
    hasSample = true;
    loading.hidden = true;
    grid.hidden = false;
    errorEl.hidden = true;
    errorEl.textContent = "";

    const cpuUsage = typeof sample?.cpu?.usagePercent === "number" && Number.isFinite(sample.cpu.usagePercent)
      ? sample.cpu.usagePercent
      : null;
    const cpuPower = typeof sample?.cpu?.powerWatts === "number" && Number.isFinite(sample.cpu.powerWatts) && sample.cpu.powerWatts > 0
      ? sample.cpu.powerWatts
      : null;
    const gpus = Array.isArray(sample?.gpus) ? sample.gpus : [];

    // Total power card
    const gpuPowerEntries = gpus
      .map((gpu) => ({
        name: shortGpuName(gpu?.name),
        watts: typeof gpu?.powerWatts === "number" && Number.isFinite(gpu.powerWatts) ? gpu.powerWatts : null,
      }))
      .filter((entry) => entry.watts !== null);

    const hasCpuPower = cpuPower !== null;
    const hasGpuPower = gpuPowerEntries.length > 0;
    if (hasCpuPower || hasGpuPower) {
      totalCard.hidden = false;
      let totalWatts = hasCpuPower ? cpuPower : 0;
      const parts = [];
      if (hasCpuPower) {
        parts.push(`CPU ${Math.round(cpuPower)} W`);
      }
      for (const entry of gpuPowerEntries) {
        totalWatts += entry.watts;
        parts.push(`${entry.name} ${Math.round(entry.watts)} W`);
      }
      const system = sample?.systemPower;
      const hasEstimate = Number.isFinite(system?.totalWatts) && Number.isFinite(system?.measuredWatts);
      totalApprox.hidden = !hasEstimate;
      if (hasEstimate) {
        const total = Math.round(system.totalWatts);
        const measured = Math.round(system.measuredWatts);
        const estimated = total - measured;
        const measuredParts = [hasCpuPower && "CPU", hasGpuPower && "GPU"].filter(Boolean).join(tx("・", ", "));
        totalTitle.textContent = hasGpuPower
          ? tx("PC全体の消費電力（推定）", "Whole-PC power (estimated)")
          : tx("グラフィックボードを除く消費電力（推定）", "Power without graphics cards (estimated)");
        totalNumber.textContent = String(total);
        totalBreakdown.title = parts.join(" · ");
        totalBreakdown.textContent = tx(
          `実測 ${measured}\u00a0W（${measuredParts}）＋ 推定 ${estimated}\u00a0W（メモリ・ストレージ・ファン・基板・電源損失）`,
          `Measured ${measured}\u00a0W (${measuredParts}) + estimated ${estimated}\u00a0W (memory, storage, fans, motherboard, PSU loss)`,
        );
        totalDisclaimer.textContent = hasGpuPower
          ? tx("モニターとNVIDIA以外のグラフィックボードは含みません。", "Excludes monitors and non-NVIDIA graphics cards.")
          : tx("モニターとグラフィックボードは含みません。", "Excludes monitors and graphics cards.");
      } else {
        totalTitle.textContent = hasCpuPower && hasGpuPower
          ? tx("CPU＋GPUの電力", "CPU + GPU power")
          : hasCpuPower
            ? tx("CPUの電力", "CPU power")
            : tx("GPUの電力", "GPU power");
        totalNumber.textContent = String(Math.round(totalWatts));
        totalBreakdown.removeAttribute("title");
        totalBreakdown.textContent = parts.join(" · ");
        totalDisclaimer.textContent = measuredDisclaimer;
      }
    } else {
      totalCard.hidden = true;
    }

    // System card: CPU usage
    if (cpuUsage === null) {
      cpuUsageRow.value.textContent = tx("測定中", "Measuring");
      cpuUsageRow.value.classList.add("is-muted");
      setMetricBar(cpuUsageRow, null);
    } else {
      cpuUsageRow.value.textContent = `${Math.round(cpuUsage)}%`;
      cpuUsageRow.value.classList.remove("is-muted");
      setMetricBar(cpuUsageRow, cpuUsage);
    }

    // System card: Memory
    const memUsed = sample?.memory?.usedBytes;
    const memTotal = sample?.memory?.totalBytes;
    if (typeof memUsed === "number" && typeof memTotal === "number" && Number.isFinite(memUsed) && Number.isFinite(memTotal) && memTotal > 0) {
      memoryRow.row.hidden = false;
      memoryRow.value.textContent = `${formatGiB(memUsed)} / ${formatGiB(memTotal)} GiB`;
      setMetricBar(memoryRow, (memUsed / memTotal) * 100);
    } else {
      memoryRow.row.hidden = true;
    }

    // System card: CPU power
    if (hasCpuPower) {
      cpuPowerRow.row.hidden = false;
      cpuPowerRow.value.textContent = `${Math.round(cpuPower)} W`;
    } else {
      cpuPowerRow.row.hidden = true;
    }

    // GPU cards
    if (sample?.gpuAvailable && gpus.length > 0) {
      noGpuNote.hidden = true;
      setGridColumns(1 + gpus.length);
      ensureGpuCards(gpus.length);
      for (let i = 0; i < gpus.length; i += 1) {
        const gpu = gpus[i];
        const card = gpuCards[i];
        const name = gpu?.name || "NVIDIA GPU";
        card.title.textContent = shortGpuName(name);
        card.title.title = name;
        card.badge.hidden = !gpu?.drivesMainDisplay;

        const usage = typeof gpu?.usagePercent === "number" && Number.isFinite(gpu.usagePercent)
          ? gpu.usagePercent
          : null;
        if (usage !== null) {
          card.usageRow.row.hidden = false;
          card.usageRow.value.textContent = `${Math.round(usage)}%`;
          setMetricBar(card.usageRow, usage);
        } else {
          card.usageRow.row.hidden = true;
        }

        const power = typeof gpu?.powerWatts === "number" && Number.isFinite(gpu.powerWatts)
          ? gpu.powerWatts
          : null;
        const limit = typeof gpu?.powerLimitWatts === "number" && Number.isFinite(gpu.powerLimitWatts) && gpu.powerLimitWatts > 0
          ? gpu.powerLimitWatts
          : null;
        if (power !== null) {
          card.powerRow.row.hidden = false;
          if (limit !== null) {
            card.powerRow.value.textContent = `${Math.round(power)} / ${Math.round(limit)} W`;
            setMetricBar(card.powerRow, (power / limit) * 100);
          } else {
            card.powerRow.value.textContent = `${Math.round(power)} W`;
            setMetricBar(card.powerRow, null);
          }
        } else {
          card.powerRow.row.hidden = true;
        }

        const vramUsed = gpu?.memoryUsedBytes;
        const vramTotal = gpu?.memoryTotalBytes;
        if (typeof vramUsed === "number" && typeof vramTotal === "number" && Number.isFinite(vramUsed) && Number.isFinite(vramTotal) && vramTotal > 0) {
          card.vramRow.row.hidden = false;
          card.vramRow.value.textContent = `${formatGiB(vramUsed)} / ${formatGiB(vramTotal)} GiB`;
          setMetricBar(card.vramRow, (vramUsed / vramTotal) * 100);
        } else {
          card.vramRow.row.hidden = true;
        }
      }
    } else {
      ensureGpuCards(0);
      setGridColumns(1);
      noGpuNote.hidden = false;
    }

    const drives = Array.isArray(sample?.drives) ? sample.drives : [];
    updateStorage(drives.filter((drive) => drive?.name && Number.isFinite(drive.totalBytes) && drive.totalBytes > 0
      && Number.isFinite(drive.freeBytes) && drive.freeBytes >= 0 && drive.freeBytes <= drive.totalBytes));

    // Footer timestamp
    const parsedTime = typeof sample?.sampledAt === "string" ? new Date(sample.sampledAt) : new Date();
    const displayDate = Number.isNaN(parsedTime.getTime()) ? new Date() : parsedTime;
    const formattedTime = timeFormat.format(displayDate);
    updatedEl.textContent = tx(`更新 ${formattedTime} · 1秒間隔`, `Updated ${formattedTime} · every 1 s`);
  }

  async function pollOnce() {
    if (disposed || paused || document.hidden || inFlight) return;
    inFlight = true;
    const tokenAtStart = resumeToken;
    clearTimer();
    let nextInterval = DEFAULT_INTERVAL_MS;
    try {
      const sample = await request("pcMonitor.sample");
      if (disposed) return;
      nextInterval = sample?.intervalMs ?? DEFAULT_INTERVAL_MS;
      applySample(sample);
      if (sample?.panelOpen === false && resumeToken === tokenAtStart) {
        paused = true;
      }
    } catch {
      if (disposed) return;
      errorEl.textContent = tx("値を取得できませんでした", "Could not read values.");
      errorEl.hidden = false;
      if (!hasSample) {
        loading.hidden = true;
      }
    } finally {
      inFlight = false;
      if (!disposed && !paused && !document.hidden) {
        scheduleNext(nextInterval);
      }
    }
  }

  function resume() {
    if (disposed) return;
    resumeToken += 1;
    paused = false;
    if (!document.hidden) {
      clearTimer();
      void pollOnce();
    }
  }

  function onVisibilityChange() {
    if (disposed) return;
    if (document.hidden) {
      clearTimer();
    } else if (!paused) {
      clearTimer();
      void pollOnce();
    }
  }

  const offPanelClosed = on("panel.closed", () => {
    paused = true;
    clearTimer();
  });
  document.addEventListener("visibilitychange", onVisibilityChange);

  if (!document.hidden) {
    void pollOnce();
  }

  return {
    refresh() {
      resume();
    },
    dispose() {
      disposed = true;
      paused = true;
      clearTimer();
      offPanelClosed();
      document.removeEventListener("visibilitychange", onVisibilityChange);
    },
  };
}
