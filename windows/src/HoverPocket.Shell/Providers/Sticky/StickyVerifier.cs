using System.IO;
using HoverPocket.Shell.Verification;

namespace HoverPocket.Shell.Providers.Sticky;

internal sealed class StickyVerifier
{
    private readonly List<string> _failures = [];

    public int Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "HoverPocket", "StickyVerify", Guid.NewGuid().ToString("N"));
        var store = new StickyNotesStore(root);

        VerifyCrud(store);
        VerifyTitleLimit(store);
        VerifyReorder(store);
        VerifyArchiveUndo(store);
        VerifyDropArchiveUndo(store);
        VerifyDeleteUndo(store);
        VerifyBlankDiscard(store);
        VerifyPreferencesPersistence(store);
        VerifyPersistence(root);
        VerifyCorruptJsonRecovery(root);

        if (_failures.Count == 0)
        {
            VerifyConsole.WriteLine("PASS sticky verify: CRUD, reorder, archive/drop/delete undo, blank discard, persistence, corrupt JSON recovery");
            VerifyConsole.WriteLine($"sticky_root={root}");
            return 0;
        }

        VerifyConsole.WriteLine("FAIL sticky verify:");
        foreach (var failure in _failures)
        {
            VerifyConsole.WriteLine($"- {failure}");
        }

        VerifyConsole.WriteLine($"sticky_root={root}");
        return 1;
    }

    private void VerifyTitleLimit(StickyNotesStore store)
    {
        var note = store.CreateNote(StickyNoteColor.Yellow);
        store.UpdateNote(note.Id, new string('a', 31), "ASCII title", StickyNoteColor.Yellow);
        var ascii = store.ActiveNotes.Single(candidate => candidate.Id == note.Id);
        if (ascii.Title.Length != 30)
        {
            _failures.Add($"title limit: expected 30 half-width characters, got {ascii.Title.Length}");
        }

        store.UpdateNote(note.Id, "あいうえおかきくけこさしすせそた", "Full-width title", StickyNoteColor.Yellow);
        var fullWidth = store.ActiveNotes.Single(candidate => candidate.Id == note.Id);
        if (fullWidth.Title != "あいうえおかきくけこさしすせそ")
        {
            _failures.Add($"title limit: full-width characters were not limited to 15, got '{fullWidth.Title}'");
        }

        store.DiscardNote(note.Id);
    }

    private void VerifyCrud(StickyNotesStore store)
    {
        var note = store.CreateNote(StickyNoteColor.Yellow);
        if (store.ActiveNotes.Count != 1 || store.ActiveNotes[0].Id != note.Id)
        {
            _failures.Add("crud: created note was not active");
            return;
        }

        if (!store.UpdateNote(note.Id, "First", "Body", StickyNoteColor.Mint))
        {
            _failures.Add("crud: update returned false");
            return;
        }

        var updated = store.ActiveNotes.Single(candidate => candidate.Id == note.Id);
        if (updated.Title != "First" || updated.Body != "Body" || updated.Color != StickyNoteColor.Mint)
        {
            _failures.Add("crud: update values were not preserved");
        }

        if (updated.UpdatedAt < updated.CreatedAt)
        {
            _failures.Add("crud: updatedAt moved before createdAt");
        }
    }

    private void VerifyReorder(StickyNotesStore store)
    {
        var second = store.CreateNote(StickyNoteColor.Pink);
        store.UpdateNote(second.Id, "Second", "Second body", StickyNoteColor.Pink);
        var third = store.CreateNote(StickyNoteColor.Blue);
        store.UpdateNote(third.Id, "Third", "Third body", StickyNoteColor.Blue);

        var first = store.ActiveNotes.First(note => note.Title == "First");
        if (!store.MoveNote(first.Id, 0))
        {
            _failures.Add("reorder: move returned false");
            return;
        }

        var order = store.ActiveNotes.Select(note => note.Title).ToArray();
        if (!order.SequenceEqual(["First", "Third", "Second"]))
        {
            _failures.Add($"reorder: unexpected active order {string.Join(",", order)}");
        }

        var sortIndexes = store.ActiveNotes.Select(note => note.SortIndex).ToArray();
        if (!sortIndexes.SequenceEqual([0d, 1d, 2d]))
        {
            _failures.Add($"reorder: sortIndex values were not normalized: {string.Join(",", sortIndexes)}");
        }
    }

    private void VerifyArchiveUndo(StickyNotesStore store)
    {
        var note = store.ActiveNotes.First(candidate => candidate.Title == "Third");
        if (!store.ArchiveNote(note.Id))
        {
            _failures.Add("archive: archive returned false");
            return;
        }

        if (store.ActiveNotes.Any(candidate => candidate.Id == note.Id) || store.LastAction?.Kind != StickyNoteUndoActionKind.Archived)
        {
            _failures.Add("archive: note remained active or undo action was not archived");
        }

        if (!store.UndoLastAction() || store.ActiveNotes.All(candidate => candidate.Id != note.Id))
        {
            _failures.Add("archive: undo did not restore archived note");
        }
    }

    private void VerifyDropArchiveUndo(StickyNotesStore store)
    {
        var dropped = store.CreateNote(StickyNoteColor.Lavender);
        store.UpdateNote(dropped.Id, "Drop archive", "Drop body", StickyNoteColor.Lavender);

        if (!store.ArchiveDroppedNote(dropped.Id))
        {
            _failures.Add("drop archive: archive dropped returned false");
            return;
        }

        if (store.ActiveNotes.Any(candidate => candidate.Id == dropped.Id) || store.LastAction?.Kind != StickyNoteUndoActionKind.Archived)
        {
            _failures.Add("drop archive: note remained active or undo action was not archived");
        }

        if (!store.UndoLastAction() || store.ActiveNotes.All(candidate => candidate.Id != dropped.Id))
        {
            _failures.Add("drop archive: undo did not restore dropped note");
        }

        store.DiscardNote(dropped.Id);
    }

    private void VerifyDeleteUndo(StickyNotesStore store)
    {
        var note = store.ActiveNotes.First(candidate => candidate.Title == "Second");
        if (!store.DeleteNote(note.Id))
        {
            _failures.Add("delete: delete returned false");
            return;
        }

        if (store.Notes.Any(candidate => candidate.Id == note.Id) || store.LastAction?.Kind != StickyNoteUndoActionKind.Deleted)
        {
            _failures.Add("delete: note remained in store or undo action was not deleted");
        }

        if (!store.UndoLastAction() || store.ActiveNotes.All(candidate => candidate.Id != note.Id))
        {
            _failures.Add("delete: undo did not restore deleted note");
        }
    }

    private void VerifyBlankDiscard(StickyNotesStore store)
    {
        var beforeCount = store.Notes.Count;
        var blank = store.CreateNote(StickyNoteColor.Lavender);
        if (!store.DiscardIfBlank(blank.Id))
        {
            _failures.Add("blank discard: blank note was not discarded");
            return;
        }

        if (store.Notes.Count != beforeCount || store.Notes.Any(note => note.Id == blank.Id))
        {
            _failures.Add("blank discard: blank note remained saved");
        }
    }

    private void VerifyPreferencesPersistence(StickyNotesStore store)
    {
        store.SetPreferences(StickyNoteGridSize.Large, showUndoToast: false);
        var reloaded = new StickyNotesStore(store.RootDirectory);
        if (reloaded.Preferences.GridSize != StickyNoteGridSize.Large || reloaded.Preferences.ShowUndoToast)
        {
            _failures.Add("preferences: grid size or undo toast visibility was not persisted");
        }
    }

    private void VerifyPersistence(string root)
    {
        var reloaded = new StickyNotesStore(root);
        var titles = reloaded.ActiveNotes.Select(note => note.Title).ToArray();
        if (!titles.SequenceEqual(["First", "Third", "Second"]))
        {
            _failures.Add($"persistence: restored order/content mismatch {string.Join(",", titles)}");
        }

        var colors = reloaded.ActiveNotes.Select(note => note.Color).ToArray();
        if (!colors.SequenceEqual([StickyNoteColor.Mint, StickyNoteColor.Blue, StickyNoteColor.Pink]))
        {
            _failures.Add($"persistence: restored colors mismatch {string.Join(",", colors)}");
        }
    }

    private void VerifyCorruptJsonRecovery(string root)
    {
        var mixed = Path.Combine(root, "mixed");
        var seed = new StickyNotesStore(mixed);
        var kept = seed.CreateNote(StickyNoteColor.Blue);
        seed.UpdateNote(kept.Id, "keep", "body", StickyNoteColor.Blue);
        var pathWithNull = Path.Combine(mixed, "notes.json");
        File.WriteAllText(pathWithNull, File.ReadAllText(pathWithNull).Insert(1, "null,"));
        var partial = new StickyNotesStore(mixed);
        if (partial.ActiveNotes.SingleOrDefault()?.Title != "keep" || partial.LastErrorMessage is null)
            _failures.Add("partial recovery: a null note hid valid notes");
        partial.CreateNote(StickyNoteColor.Yellow);
        if (!Directory.EnumerateFiles(mixed, "*.recovery").Any()) _failures.Add("partial recovery: original notes missing");

        File.WriteAllText(Path.Combine(root, "notes.json"), "{ not valid json");
        File.WriteAllText(Path.Combine(root, "settings.json"), "{ not valid json");

        var paths = new[] { Path.Combine(root, "notes.json"), Path.Combine(root, "settings.json") };
        var original = paths.Select(File.ReadAllBytes).ToArray();
        var recovered = new StickyNotesStore(root);
        if (!paths.Select((p, i) => File.ReadAllBytes(p).SequenceEqual(original[i])).All(matches => matches))
            _failures.Add("corrupt sticky documents changed during load");
        if (recovered.ActiveNotes.Count != 0
            || recovered.Preferences.GridSize != StickyNoteGridSize.Medium
            || !recovered.Preferences.ShowUndoToast)
        {
            _failures.Add("corrupt JSON: defaults were not restored");
            return;
        }

        var note = recovered.CreateNote(StickyNoteColor.Yellow);
        recovered.UpdateNote(note.Id, "Recovered", "Writable after corrupt JSON", StickyNoteColor.Yellow);

        recovered.SetGridSize(StickyNoteGridSize.Medium);
        foreach (var (path, i) in paths.Select((p, index) => (p, index)))
        {
            if (!Directory.EnumerateFiles(root, Path.GetFileName(path) + ".*.recovery")
                .Any(p => File.ReadAllBytes(p).SequenceEqual(original[i])))
                _failures.Add("first sticky edit did not retain the unreadable document");
        }
        var saved = File.ReadAllBytes(paths[0]);
        using (File.Open(paths[0], FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { recovered.UpdateNote(note.Id, "Recovered", "second edit", StickyNoteColor.Yellow); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (!saved.SequenceEqual(File.ReadAllBytes(paths[0])) || Directory.EnumerateFiles(root, "*.tmp").Any())
                _failures.Add("failed sticky save changed the document or left temporary data");
        }

        var reloaded = new StickyNotesStore(root);
        if (reloaded.ActiveNotes.Count != 1 || reloaded.ActiveNotes[0].Title != "Recovered")
        {
            _failures.Add("corrupt JSON: store was not writable after recovery");
        }
    }
}
