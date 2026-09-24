using System.Collections.Generic;
using System.Text;

namespace LibreKO;

public readonly record struct LogUpdate(string? Rebuild, int RemoveParagraphs, string Append);

public sealed class LogBuffer
{
    private const char ParagraphBreak = '\n';

    private readonly int _capacity;
    private readonly Queue<string> _lines = new();
    private readonly Queue<int> _shown = new();
    private readonly List<string> _pending = new();
    private bool _rebuild;

    public LogBuffer(int capacity) => _capacity = capacity;

    public bool Dirty => _rebuild || _pending.Count > 0;

    public void Add(string line)
    {
        _lines.Enqueue(line);
        while (_lines.Count > _capacity) _lines.Dequeue();
        if (_rebuild) return;
        _pending.Add(line);
        if (_pending.Count < _capacity) return;
        _rebuild = true;
        _pending.Clear();
    }

    public LogUpdate TakeUpdate()
    {
        int evict = _shown.Count + _pending.Count - _capacity;
        if (_rebuild || evict >= _shown.Count || EvictsMultiParagraph(evict))
            return Rebuild();

        int removed = 0;
        for (int i = 0; i < evict; i++)
            removed += _shown.Dequeue();

        var text = new StringBuilder();
        foreach (string line in _pending)
        {
            if (_shown.Count > 0) text.Append(ParagraphBreak);
            text.Append(line);
            _shown.Enqueue(Paragraphs(line));
        }
        _pending.Clear();
        return new LogUpdate(null, removed, text.ToString());
    }

    private LogUpdate Rebuild()
    {
        _rebuild = false;
        _pending.Clear();
        _shown.Clear();
        foreach (string line in _lines) _shown.Enqueue(Paragraphs(line));
        return new LogUpdate(string.Join(ParagraphBreak, _lines), 0, "");
    }

    private bool EvictsMultiParagraph(int evict)
    {
        int i = 0;
        foreach (int paragraphs in _shown)
        {
            if (i++ >= evict) return false;
            if (paragraphs > 1) return true;
        }
        return false;
    }

    private static int Paragraphs(string line)
    {
        int count = 1;
        foreach (char c in line)
            if (c == ParagraphBreak) count++;
        return count;
    }
}
