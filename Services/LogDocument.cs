using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using KMRLauncherMvvm.Models;

namespace KMRLauncherMvvm.Services;

public sealed class LogDocument(string path, LogFile file, ModIndex mods)
{
    public string Path { get; } = path;
    public LogFile File { get; } = file;
    public List<LogLine> Lines { get; } = [];
    public long Length { get; private set; }

    private long _offset;

    public bool WasReset { get; private set; }

    public List<LogLine> ReadMore(bool final)
    {
        WasReset = false;
        var added = new List<LogLine>();
        if (!System.IO.File.Exists(Path)) return added;

        using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        Length = stream.Length;
        if (stream.Length < _offset)
        {
            Lines.Clear();
            _offset = 0;
            WasReset = true;
        }

        if (stream.Length == _offset) return added;

        stream.Seek(_offset, SeekOrigin.Begin);
        var bytes = new byte[stream.Length - _offset];
        stream.ReadExactly(bytes);

        var end = final ? bytes.Length : Array.LastIndexOf(bytes, (byte)'\n') + 1;
        if (end <= 0) return added;
        _offset += end;

        var text = Encoding.UTF8.GetString(bytes, 0, end);
        if (text.EndsWith('\n')) text = text[..^1];
        foreach (var rawLine in text.Split('\n'))
        {
            var line = LogParser.Parse(rawLine.TrimEnd('\r'), Lines.Count + 1, File, Lines.Count > 0 ? Lines[^1] : null);
            if (line is { IsError: true, IsContinuation: false }) line.Mod = LogParser.ModOf(line, mods) ?? "";
            Lines.Add(line);
            added.Add(line);
        }

        return added;
    }

    public static LogDocument ReadAll(string path, LogFile file, ModIndex mods)
    {
        var document = new LogDocument(path, file, mods);
        document.ReadMore(final: true);
        return document;
    }
}
