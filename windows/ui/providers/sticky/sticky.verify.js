import { request } from "../../js/bridge.js";

const COLORS = ["yellow", "pink", "mint", "blue", "lavender"];

export async function verifyStickyDoubleClick() {
  const root = () => document.querySelector(".sticky-root");
  const board = () => root()?.querySelector(".sticky-board");
  const domNoteCount = () => {
    const countNumber = Number(root()?.querySelector(".sticky-count")?.textContent);
    const cards = root()?.querySelectorAll(".sticky-note").length ?? 0;
    return Number.isFinite(countNumber) && countNumber === cards ? countNumber : -1;
  };
  const sleep = (ms) => new Promise((resolve) => window.setTimeout(resolve, ms));
  const waitUntil = async (predicate, timeoutMs = 400) => {
    const deadline = performance.now() + timeoutMs;
    while (performance.now() < deadline) {
      if (predicate()) return true;
      await sleep(10);
    }
    return predicate();
  };
  const dblclick = (target) => {
    target.dispatchEvent(new MouseEvent("dblclick", { bubbles: true, cancelable: true }));
  };

  if (!await waitUntil(() => Boolean(board()), 500)) {
    return false;
  }

  const initialState = await request("sticky.getState");
  const initialIds = new Set((initialState?.notes ?? []).map((note) => note.id));
  const initialCount = initialIds.size;
  if (!await waitUntil(() => domNoteCount() === initialCount, 400)) {
    return false;
  }

  const initialSwatch = root()?.querySelector(".sticky-header .sticky-swatch.is-selected");
  const originalColor = COLORS.find((color) => initialSwatch?.classList.contains(`sticky-note-${color}`)) ?? "yellow";
  const targetColor = originalColor === "pink" ? "mint" : "pink";

  try {
    const targetSwatch = root()?.querySelector(`.sticky-header .sticky-swatch.sticky-note-${targetColor}`);
    if (!targetSwatch) return false;
    targetSwatch.click();
    if (!await waitUntil(() => Boolean(root()?.querySelector(`.sticky-header .sticky-swatch.sticky-note-${targetColor}.is-selected`)), 200)) {
      return false;
    }

    const emptyTarget = board()?.querySelector(".sticky-empty")
      ?? board()?.querySelector(".sticky-grid")
      ?? board();
    if (!emptyTarget) return false;
    dblclick(emptyTarget);

    if (!await waitUntil(() => Boolean(root()?.querySelector(".sticky-editor")) && domNoteCount() === initialCount + 1, 400)) {
      return false;
    }
    const editorA = root()?.querySelector(".sticky-editor");
    if (!editorA || !editorA.classList.contains(`sticky-note-${targetColor}`)) {
      return false;
    }

    const gridB = board()?.querySelector(".sticky-grid");
    if (!gridB) return false;
    gridB.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
    if (!await waitUntil(() => !root()?.querySelector(".sticky-editor") && domNoteCount() === initialCount, 400)) {
      return false;
    }

    if (!board()?.querySelector(".sticky-note:not(.sticky-editor)")) {
      const seedTarget = board()?.querySelector(".sticky-empty") ?? board()?.querySelector(".sticky-grid") ?? board();
      if (!seedTarget) return false;
      dblclick(seedTarget);
      if (!await waitUntil(() => Boolean(root()?.querySelector(".sticky-editor .sticky-title-input")), 400)) {
        return false;
      }
      const titleInput = root().querySelector(".sticky-editor .sticky-title-input");
      titleInput.value = "Verify";
      titleInput.dispatchEvent(new Event("input", { bubbles: true }));
      const seedGrid = board()?.querySelector(".sticky-grid");
      if (!seedGrid) return false;
      seedGrid.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
      if (!await waitUntil(() => !root()?.querySelector(".sticky-editor") && Boolean(board()?.querySelector(".sticky-note:not(.sticky-editor)")), 400)) {
        return false;
      }
    }

    const previewCard = board()?.querySelector(".sticky-note:not(.sticky-editor)");
    const countBeforeCardDblClick = domNoteCount();
    if (!previewCard || countBeforeCardDblClick < 1) return false;
    dblclick(previewCard);
    const cardTitle = previewCard.querySelector(".sticky-note-title");
    if (cardTitle) dblclick(cardTitle);
    const trash = board()?.querySelector(".sticky-trash");
    if (trash) dblclick(trash);
    await sleep(60);
    if (domNoteCount() !== countBeforeCardDblClick || root()?.querySelector(".sticky-editor")) {
      return false;
    }

    const burstGrid = board()?.querySelector(".sticky-grid");
    if (!burstGrid) return false;
    dblclick(burstGrid);
    dblclick(burstGrid);
    if (!await waitUntil(() => Boolean(root()?.querySelector(".sticky-editor")) && domNoteCount() >= countBeforeCardDblClick + 1, 400)) {
      return false;
    }
    await sleep(80);
    const stateAfterBurst = await request("sticky.getState");
    if (domNoteCount() !== countBeforeCardDblClick + 1
      || root()?.querySelectorAll(".sticky-editor").length !== 1
      || (stateAfterBurst?.notes?.length ?? -1) !== countBeforeCardDblClick + 1) {
      return false;
    }

    const afterBurstGrid = board()?.querySelector(".sticky-grid");
    if (!afterBurstGrid) return false;
    afterBurstGrid.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
    if (!await waitUntil(() => !root()?.querySelector(".sticky-editor") && domNoteCount() === countBeforeCardDblClick, 400)) {
      return false;
    }

    return true;
  } finally {
    try {
      const openGrid = board()?.querySelector(".sticky-grid");
      if (root()?.querySelector(".sticky-editor") && openGrid) {
        openGrid.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
        await waitUntil(() => !root()?.querySelector(".sticky-editor"), 300);
      }
      const currentState = await request("sticky.getState");
      const createdNotes = (currentState?.notes ?? []).filter((note) => !initialIds.has(note.id));
      for (const note of createdNotes) {
        await request("sticky.discard", { id: note.id });
      }
      if (createdNotes.length > 0) {
        document.querySelector("[data-refresh]")?.click();
        await waitUntil(() => domNoteCount() === initialCount, 400);
      }
      const originalSwatch = root()?.querySelector(`.sticky-header .sticky-swatch.sticky-note-${originalColor}`);
      if (originalSwatch && !originalSwatch.classList.contains("is-selected")) {
        originalSwatch.click();
      }
    } catch {
      // Cleanup failure should not mask the verification outcome.
    }
  }
}
