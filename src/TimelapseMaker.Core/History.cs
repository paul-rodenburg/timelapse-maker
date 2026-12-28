namespace TimelapseMaker.Core;

/// <summary>Undo and redo for something of which the complete state can be captured.</summary>
public sealed class History<T>(T current) where T : class, IEquatable<T>
{
    private const int Limit = 100;
    private const long MergeTime = 1000; // Milliseconds.

    private readonly List<T> _undo = [], _redo = [];
    private T _current = current;
    private string? _lastKind;
    private long _lastTime;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Reset(T now)
    {
        _undo.Clear();
        _redo.Clear();
        (_current, _lastKind) = (now, null);
    }

    /// <summary>Takes over changes that are not the user's, so that they do not become a step of their own.</summary>
    public void Refresh(T now) => _current = now;

    /// <summary>Records a change by the user.</summary>
    /// <param name="kind">Changes of the same kind in quick succession, like moving a slider, become one step.</param>
    public void Record(T now, string? kind = null, long? time = null)
    {
        if (now.Equals(_current)) return;
        long at = time ?? Environment.TickCount64;
        bool merge = kind is not null && kind == _lastKind && at - _lastTime < MergeTime && _undo.Count > 0;
        if (!merge) Push(_undo, _current);
        _redo.Clear();
        (_current, _lastKind, _lastTime) = (now, kind, at);
        if (!merge || !_undo[^1].Equals(now)) return;
        _undo.RemoveAt(_undo.Count - 1); // Back where it started.
        _lastKind = null;
    }

    /// <summary>Goes one step back and returns the state to restore, or null when there is none.</summary>
    /// <param name="now">The present state, which redo returns to.</param>
    public T? Undo(T now) => Move(_undo, _redo, now);

    public T? Redo(T now) => Move(_redo, _undo, now);

    /// <summary>Applies something that happened outside the user's own changes to every step.</summary>
    public void Rewrite(Func<T, T> change)
    {
        for (int i = 0; i < _undo.Count; i++) _undo[i] = change(_undo[i]);
        for (int i = 0; i < _redo.Count; i++) _redo[i] = change(_redo[i]);
    }

    private T? Move(List<T> from, List<T> to, T now)
    {
        if (from.Count == 0) return null;
        Push(to, now);
        _current = from[^1];
        from.RemoveAt(from.Count - 1);
        _lastKind = null;
        return _current;
    }

    private static void Push(List<T> list, T state)
    {
        list.Add(state);
        if (list.Count > Limit) list.RemoveAt(0);
    }
}
