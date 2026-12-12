import { renderCalendarProvider } from "./calendar.js";

// Use an isolated bridge. The checks must never contact an account or write a real event.
export async function verifyCalendarInteractions() {
  const host = document.createElement("div");
  host.style.cssText = "position:fixed;left:-2000px;width:520px;height:294px";
  document.body.append(host);
  const calls = [];
  const pause = () => new Promise(resolve => setTimeout(resolve, 0));
  const check = (ok, message) => { if (!ok) throw Error(message); };
  const get = selector => host.querySelector(selector);
  const count = method => calls.filter(call => call.method === method).length;
  const today = new Date();
  function month(date) {
    const first = new Date(date.getFullYear(), date.getMonth(), 1);
    return {
      connectionStatus: "signed_in", loadStatus: "loaded", updatedAt: new Date().toISOString(),
      monthAnchor: first.toISOString(), selectedDate: date.toISOString(), selectedEvents: [],
      sources: [{ id: "example", title: "Example", canWrite: true }],
      dayCells: Array.from({ length: 42 }, (_, i) => {
        const day = new Date(first);
        day.setDate(1 - first.getDay() + i);
        return {
          date: day.toISOString(), dayNumber: day.getDate(), events: [],
          isInDisplayedMonth: day.getMonth() === first.getMonth(),
          isSelected: day.toDateString() === date.toDateString(),
        };
      }),
    };
  }
  let release;
  const request = async (method, params) => {
    calls.push({ method, params });
    if (method === "calendar.getState") return month(today);
    if (method === "calendar.loadMonth") return month(new Date(params.selectedDate));
    if (method === "calendar.createDefaultDraft") {
      const start = new Date(params.date);
      start.setHours(9);
      return { draft: { calendarId: "example", start, end: new Date(+start + 3600000) } };
    }
    if (method === "calendar.createEvent") return new Promise(resolve => { release = resolve; });
    return {};
  };

  const provider = renderCalendarProvider({ container: host, request, state: { settings: { language: "ja" } } });
  try {
    await pause();
    await provider.refresh({ panelOpened: true });
    check(count("calendar.loadMonth") === 0, "Fresh month was fetched again");
    const day = get(".hp-calendar-day:not(.is-outside):not(.is-selected)");
    day.click();
    check(day.isConnected && day.classList.contains("is-selected"), "Date selection rebuilt or delayed the grid");
    day.dispatchEvent(new MouseEvent("dblclick"));
    await pause();
    const form = get(".hp-calendar-editor");
    get("[data-title]").value = "Test";
    get("[data-allday]").click();
    const start = get("[data-start]").value;
    form.requestSubmit();
    form.requestSubmit();
    check(count("calendar.createEvent") === 1, "Duplicate submission");
    const first = calls.find(call => call.method === "calendar.createEvent").params;
    check(first.draft.start.startsWith(start + "T00:00") && first.draft.end > first.draft.start,
      "All-day dates must use local midnight and an exclusive end");
    release({ loadStatus: "failed", message: "test error" });
    await pause();
    check(form.isConnected && get("[data-title]").value === "Test" && !get("[role=alert]").hidden, "Draft lost");
    form.requestSubmit();
    check(first.requestId && first.requestId === calls.at(-1).params.requestId, "Retry changed event identity");
    release({ ...month(today), loadStatus: "failed", mutationSucceeded: true });
    await pause();
    check(!form.isConnected && get("[role=alert]"), "Confirmed save was treated as a failed edit");
    await provider.refresh();
    check(count("calendar.loadMonth") === 1 && calls.find(c => c.method === "calendar.loadMonth").params.allowCache === false,
      "Manual refresh did not bypass cache");
    get("[data-next]").click();
    get("[data-next]").click();
    for (let i = 0; i < 40 && count("calendar.loadMonth") < 2; i++) {
      await new Promise(resolve => setTimeout(resolve, 10));
    }
    const target = new Date(today.getFullYear(), today.getMonth() + 2, 1);
    const loads = calls.filter(c => c.method === "calendar.loadMonth");
    check(loads.length === 2 && +new Date(loads[1].params.month) === +target, "Wrong month after fast navigation");
    return true;
  } finally {
    provider.dispose();
    host.remove();
  }
}
