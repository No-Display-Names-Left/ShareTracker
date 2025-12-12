using System;
using System.Collections.Generic;

namespace ShareTracker.UI.Services
{
    // Simple generic in-memory undo/redo manager. Stores arbitrary entries and exposes push/undo/redo.
    // Not thread-safe - intended for use from UI thread.
    public class UndoRedoManager<TEntry>
    {
        private readonly Stack<TEntry> _undo = new();
        private readonly Stack<TEntry> _redo = new();

        // Raised when CanUndo/CanRedo state may have changed
        public event Action? StateChanged;

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
            StateChanged?.Invoke();
        }

        public void Push(TEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            _undo.Push(entry);
            _redo.Clear();
            StateChanged?.Invoke();
        }

        public TEntry? Undo()
        {
            if (!CanUndo) return default;
            var e = _undo.Pop();
            _redo.Push(e);
            StateChanged?.Invoke();
            return e;
        }

        public TEntry? Redo()
        {
            if (!CanRedo) return default;
            var e = _redo.Pop();
            _undo.Push(e);
            StateChanged?.Invoke();
            return e;
        }
    }
}
