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
  const mouse = (type, detail) => new MouseEvent(type, { bubbles: true, cancelable: true, button: 0, detail });
  const doubleClick = (target) => {
    target.dispatchEvent(mouse("mousedown", 1));
    target.dispatchEvent(mouse("mouseup", 1));
    target.dispatchEvent(mouse("click", 1));
    target.dispatchEvent(mouse("mousedown", 2));
    target.dispatchEvent(mouse("mouseup", 2));
    target.dispatchEvent(mouse("click", 2));
    target.dispatchEvent(mouse("dblclick", 2));
  };
  const secondPressOnly = (target) => {
    target.dispatchEvent(mouse("mousedown", 2));
    target.dispatchEvent(mouse("mouseup", 2));
    target.dispatchEvent(mouse("dblclick", 2));
  };
  const startEditingTitledNote = async (title) => {
    const target = board()?.querySelector(".sticky-grid")
      ?? board()?.querySelector(".sticky-empty")
      ?? board();
    if (!target) return false;
    doubleClick(target);
    if (!await waitUntil(() => Boolean(root()?.querySelector(".sticky-editor .sticky-title-input")), 1500)) {
      return false;
    }
    const titleInput = root().querySelector(".sticky-editor .sticky-title-input");
    titleInput.value = title;
    titleInput.dispatchEvent(new Event("input", { bubbles: true }));
    return true;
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
    doubleClick(emptyTarget);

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
      doubleClick(seedTarget);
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
    secondPressOnly(previewCard);
    const cardTitle = previewCard.querySelector(".sticky-note-title");
    if (cardTitle) secondPressOnly(cardTitle);
    const trash = board()?.querySelector(".sticky-trash");
    if (trash) secondPressOnly(trash);
    await sleep(60);
    if (domNoteCount() !== countBeforeCardDblClick || root()?.querySelector(".sticky-editor")) {
      return false;
    }

    const burstGrid = board()?.querySelector(".sticky-grid");
    if (!burstGrid) return false;
    doubleClick(burstGrid);
    doubleClick(burstGrid);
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

    // 5a: Rerender finishes before the second mousedown.
    const titleBeforePress = "Verify before press";
    if (!await startEditingTitledNote(titleBeforePress)) return false;
    const grid5aFirst = board()?.querySelector(".sticky-grid");
    if (!grid5aFirst) return false;
    grid5aFirst.dispatchEvent(mouse("mousedown", 1));
    grid5aFirst.dispatchEvent(mouse("mouseup", 1));
    grid5aFirst.dispatchEvent(mouse("click", 1));
    if (!await waitUntil(() => !root()?.querySelector(".sticky-editor"), 1500)) {
      return false;
    }
    const state5aSaved = await request("sticky.getState");
    const savedNote5a = (state5aSaved?.notes ?? []).find((note) => note.title === titleBeforePress);
    const count5a = domNoteCount();
    if (!savedNote5a || (state5aSaved?.notes?.length ?? -1) !== count5a) {
      return false;
    }
    const grid5aSecond = board()?.querySelector(".sticky-grid");
    if (!grid5aSecond) return false;
    grid5aSecond.dispatchEvent(mouse("mousedown", 2));
    grid5aSecond.dispatchEvent(mouse("mouseup", 2));
    grid5aSecond.dispatchEvent(mouse("click", 2));
    grid5aSecond.dispatchEvent(mouse("dblclick", 2));
    if (!await waitUntil(() => Boolean(root()?.querySelector(".sticky-editor")) && domNoteCount() === count5a + 1, 1500)) {
      return false;
    }
    const state5aAfter = await request("sticky.getState");
    if ((state5aAfter?.notes?.length ?? -1) !== count5a + 1
      || !(state5aAfter?.notes ?? []).some((note) => note.id === savedNote5a.id && note.title === titleBeforePress)
      || !board()?.querySelector(`.sticky-note:not(.sticky-editor)[data-sticky-note-id="${savedNote5a.id}"]`)
      || root()?.querySelector(".sticky-editor .sticky-title-input")?.value !== "") {
      return false;
    }
    const closeGrid5a = board()?.querySelector(".sticky-grid");
    if (!closeGrid5a) return false;
    closeGrid5a.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
    if (!await waitUntil(() => !root()?.querySelector(".sticky-editor") && domNoteCount() === count5a, 1500)) {
      return false;
    }

    // 5b: Rerender happens between second mousedown and mouseup; triple-click must keep the new note open.
    const titleDuringPress = "Verify during press";
    if (!await startEditingTitledNote(titleDuringPress)) return false;
    const count5b = domNoteCount();
    const grid5b = board()?.querySelector(".sticky-grid");
    if (!grid5b || count5b < 1) return false;
    grid5b.dispatchEvent(mouse("mousedown", 1));
    grid5b.dispatchEvent(mouse("mouseup", 1));
    grid5b.dispatchEvent(mouse("click", 1));
    grid5b.dispatchEvent(mouse("mousedown", 2));
    if (!await waitUntil(() => Boolean(root()?.querySelector(".sticky-editor")) && domNoteCount() === count5b + 1, 1500)) {
      return false;
    }
    const state5bAfter = await request("sticky.getState");
    const savedNote5b = (state5bAfter?.notes ?? []).find((note) => note.title === titleDuringPress);
    if (!savedNote5b
      || (state5bAfter?.notes?.length ?? -1) !== count5b + 1
      || !board()?.querySelector(`.sticky-note:not(.sticky-editor)[data-sticky-note-id="${savedNote5b.id}"]`)
      || root()?.querySelector(".sticky-editor .sticky-title-input")?.value !== "") {
      return false;
    }
    const grid5bTriple = board()?.querySelector(".sticky-grid");
    if (!grid5bTriple) return false;
    grid5bTriple.dispatchEvent(mouse("mousedown", 3));
    grid5bTriple.dispatchEvent(mouse("mouseup", 3));
    grid5bTriple.dispatchEvent(mouse("click", 3));
    await sleep(300);
    if (!root()?.querySelector(".sticky-editor")
      || domNoteCount() !== count5b + 1
      || root()?.querySelector(".sticky-editor .sticky-title-input")?.value !== "") {
      return false;
    }
    const closeGrid5b = board()?.querySelector(".sticky-grid");
    if (!closeGrid5b) return false;
    closeGrid5b.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
    if (!await waitUntil(() => !root()?.querySelector(".sticky-editor") && domNoteCount() === count5b, 1500)) {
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
