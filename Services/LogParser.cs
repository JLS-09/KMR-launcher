using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using KMRLauncherMvvm.Models;

namespace KMRLauncherMvvm.Services;

public enum LogLevel
{
    Log,
    Warning,
    Error
}

public sealed class LogLine(int number, LogLevel level, string text, string raw, bool isContinuation, bool isCrash)
{
    public int Number { get; } = number;
    public string NumberText => Number.ToString("N0", CultureInfo.InvariantCulture);
    public LogLevel Level { get; } = level;
    public string LevelText => IsContinuation ? "" : Level switch
    {
        LogLevel.Error => "ERR",
        LogLevel.Warning => "WRN",
        _ => "LOG"
    };
    public string Text { get; } = text;
    public string Raw { get; } = raw;
    public bool IsContinuation { get; } = isContinuation;
    public bool IsCrash { get; } = isCrash;
    public bool IsError => Level == LogLevel.Error;
    public bool IsWarning => Level == LogLevel.Warning;
    public bool IsLog => Level == LogLevel.Log;
    public string? Mod { get; set; }
}

public static partial class LogParser
{
    public static readonly string[] CrashMarkers =
        ["KSP_x64.exe caused an ", "Unhandled page fault", "Unhandled exception", "Crash!!!"];

    [GeneratedRegex(@"^\[(LOG|WRN|ERR|EXC|AST) (\d{1,2}:\d\d:\d\d(?:\.\d+)?)\]:? ?(.*)$")]
    private static partial Regex KspLine();

    [GeneratedRegex(@"^(?:[0-9a-f]{4}:)?(err|fixme|warn):", RegexOptions.IgnoreCase)]
    private static partial Regex WineLine();

    [GeneratedRegex(@"^\[\d{1,2}:\d\d:\d\d(?:\.\d+)?\] ")]
    private static partial Regex TimePrefix();

    [GeneratedRegex(@"GameData[/\\]([^\s""':,;()\]]+)", RegexOptions.IgnoreCase)]
    private static partial Regex GameDataPath();

    public static bool IsCrashLine(string line) => CrashMarkers.Any(m => line.Contains(m, StringComparison.Ordinal));

    public static LogLine Parse(string raw, int number, LogFile file, LogLine? previous)
    {
        var crash = IsCrashLine(raw);

        if (file == LogFile.Ksp)
        {
            var match = KspLine().Match(raw);
            if (match.Success)
            {
                var level = match.Groups[1].Value switch
                {
                    "WRN" => LogLevel.Warning,
                    "ERR" or "EXC" or "AST" => LogLevel.Error,
                    _ => crash ? LogLevel.Error : LogLevel.Log
                };
                return new LogLine(number, level, $"[{match.Groups[2].Value}] {match.Groups[3].Value}", raw, false, crash);
            }

            if (previous is not null && !crash)
                return new LogLine(number, previous.Level, raw, raw, true, false) { Mod = previous.Mod };
            return new LogLine(number, crash ? LogLevel.Error : LogLevel.Log, raw, raw, false, crash);
        }

        return new LogLine(number, crash ? LogLevel.Error : PlainLevel(raw), raw, raw, false, crash);
    }

    private static LogLevel PlainLevel(string line)
    {
        var wine = WineLine().Match(line);
        if (wine.Success)
            return wine.Groups[1].Value.Equals("err", StringComparison.OrdinalIgnoreCase) ? LogLevel.Error : LogLevel.Warning;
        if (line.Contains("ERROR: ", StringComparison.Ordinal)) return LogLevel.Error;
        if (line.Contains("WARNING: ", StringComparison.Ordinal)) return LogLevel.Warning;
        return LogLevel.Log;
    }

    public static string CrashText(string line)
    {
        var text = line.Trim();
        var ksp = KspLine().Match(text);
        if (ksp.Success) text = ksp.Groups[3].Value;
        if (text.StartsWith("wine: ", StringComparison.Ordinal)) text = text["wine: ".Length..];
        return text.Trim();
    }

    public static string? ModOf(LogLine line, ModIndex mods)
    {
        var text = TimePrefix().Replace(line.Text, "");
        if (text.StartsWith('[') && text.IndexOf(']') is > 1 and var end &&
            mods.ByTag(text[1..end]) is { } tagged)
            return tagged;

        foreach (Match match in GameDataPath().Matches(text))
            if (mods.ByPath(match.Groups[1].Value) is { } owner)
                return owner;

        return null;
    }
}

public sealed class ModIndex
{
    public static readonly ModIndex Empty = new([], []);

    private readonly Dictionary<string, string> _tags = [];
    private readonly Dictionary<string, string?> _folders = [];

    public ModIndex(IEnumerable<(string Identifier, string? Name)> mods,
        IEnumerable<(string Identifier, IEnumerable<string> Files)> files)
    {
        foreach (var (identifier, name) in mods)
        {
            _tags.TryAdd(Normalize(identifier), identifier);
            if (!string.IsNullOrWhiteSpace(name)) _tags.TryAdd(Normalize(name), identifier);
        }

        foreach (var (identifier, owned) in files)
        foreach (var file in owned)
        {
            var parts = file.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || !parts[0].Equals("GameData", StringComparison.OrdinalIgnoreCase)) continue;

            for (var depth = 2; depth < parts.Length; depth++)
            {
                var folder = string.Join('/', parts[1..depth]).ToLowerInvariant();
                if (!_folders.TryGetValue(folder, out var owner)) _folders[folder] = identifier;
                else if (owner != identifier) _folders[folder] = null;
            }
        }
    }

    public static ModIndex For(Instance instance, Func<string, string?>? nameOf = null) => new(
        instance.Mods.Select(m => (m.Identifier, nameOf?.Invoke(m.Identifier)))
            .Concat(instance.UnmanagedDlls.Keys.Select(k => (k, (string?)null))),
        instance.ModRecords.Select(r => (r.Key, (IEnumerable<string>)r.Value.Files)));

    public string? ByTag(string tag) => _tags.GetValueOrDefault(Normalize(tag));

    public string? ByPath(string pathUnderGameData)
    {
        var parts = pathUnderGameData.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var depth = parts.Length; depth >= 1; depth--)
        {
            var folder = string.Join('/', parts[..depth]).ToLowerInvariant();
            if (_folders.TryGetValue(folder, out var owner)) return owner;
        }

        return null;
    }

    private static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
            if (char.IsLetterOrDigit(c)) builder.Append(char.ToLowerInvariant(c));
        return builder.ToString();
    }
}
