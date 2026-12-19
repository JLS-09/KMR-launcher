using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using KMRLauncherMvvm.Models;

namespace KMRLauncherMvvm.Services;

public class LogStore
{
    public const string FolderName = "logs";
    public const string SessionFileName = "session.json";
    public const string LaunchFileName = "launch.log";
    public const string KspFileName = "KSP.log";
    public const string PlayerFileName = "Player.log";
    public const int DefaultKeep = 20;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public LogSession? Current { get; private set; }

    public event Action<Instance>? Changed;

    public static string Folder(Instance instance) =>
        Path.Combine(InstanceStore.DataFolder(instance.RootPath), FolderName);

    public static string FileName(LogFile file) => file switch
    {
        LogFile.Ksp => KspFileName,
        LogFile.Player => PlayerFileName,
        _ => LaunchFileName
    };

    public LogSession Start(Instance instance, DateTime now, int keep)
    {
        var root = Folder(instance);
        Directory.CreateDirectory(root);
        if (keep > 0) Prune(root, keep - 1);

        var name = now.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture);
        var folder = Path.Combine(root, name);
        for (var n = 2; Directory.Exists(folder); n++) folder = Path.Combine(root, $"{name}-{n}");
        Directory.CreateDirectory(folder);

        var session = new LogSession
        {
            Started = now,
            Runner = instance.Runner,
            Status = SessionStatus.Running,
            Folder = folder
        };
        Save(session);
        Current = session;
        Changed?.Invoke(instance);
        return session;
    }

    public static StreamWriter OpenLaunchLog(LogSession session) =>
        new(new FileStream(Path.Combine(session.Folder, LaunchFileName), FileMode.Append, FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };

    public void KspStarted(Instance instance, LogSession session, DateTime at)
    {
        session.KspStarted = at;
        Save(session);
        Changed?.Invoke(instance);
    }

    public void Finish(Instance instance, LogSession session, SessionEnd end)
    {
        session.Ended = end.Ended;
        session.KspStarted = end.KspStarted;
        session.ExitCode = end.ExitCode;

        try
        {
            CopyIfWritten(Path.Combine(instance.RootPath, KspFileName), session);
            if (PlayerLogSource(instance) is { } player) CopyIfWritten(player, session);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        if (end.Stopped) session.Status = SessionStatus.Stopped;
        else if (end.KspStarted is null)
        {
            session.Status = SessionStatus.DidntStart;
            session.Error = end.Error ?? (end.ExitCode is { } code and not 0
                ? $"Exited with code {code} before KSP started"
                : null);
        }
        else if (FindCrash(session.Folder) is { } crash)
        {
            session.Status = SessionStatus.Crashed;
            (session.CrashFile, session.CrashLine, session.CrashText) = crash;
        }
        else if (end.ExitCode is { } code and not 0)
        {
            session.Status = SessionStatus.Crashed;
            session.CrashText = $"KSP exited with code {code}";
        }
        else session.Status = SessionStatus.Exited;

        Save(session);
        if (Current == session) Current = null;
        Changed?.Invoke(instance);
    }

    public IReadOnlyList<LogSession> List(Instance instance)
    {
        var root = Folder(instance);
        if (!Directory.Exists(root)) return [];

        var sessions = new List<LogSession>();
        foreach (var folder in Directory.EnumerateDirectories(root).OrderByDescending(Path.GetFileName, StringComparer.Ordinal))
        {
            var session = Read(folder);
            if (session is null) continue;
            if (session.Status == SessionStatus.Running && Current?.Folder != folder)
                session.Status = SessionStatus.Exited;
            sessions.Add(session);
        }

        return sessions;
    }

    public static string? Source(Instance instance, LogSession session, LogFile file, bool live)
    {
        if (!live || file == LogFile.Launch) return Path.Combine(session.Folder, FileName(file));

        var path = file == LogFile.Ksp ? Path.Combine(instance.RootPath, KspFileName) : PlayerLogSource(instance);
        return path is not null && File.Exists(path) && File.GetLastWriteTime(path) >= session.Started ? path : null;
    }

    public static string? PlayerLogSource(Instance instance)
    {
        var users = Path.Combine(instance.PrefixPath, "drive_c", "users");
        if (string.IsNullOrWhiteSpace(instance.PrefixPath) || !Directory.Exists(users)) return null;

        return Directory.EnumerateDirectories(users)
            .Select(user => Path.Combine(user, "AppData", "LocalLow", "Squad", "Kerbal Space Program", PlayerFileName))
            .Where(File.Exists)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    public static (LogFile File, int Line, string Text)? FindCrash(string folder)
    {
        LogFile[] order = [LogFile.Player, LogFile.Launch, LogFile.Ksp];
        var files = order.Select(f => (File: f, Path: Path.Combine(folder, FileName(f))))
            .Where(f => File.Exists(f.Path))
            .Select(f => (f.File, Lines: ReadLines(f.Path)))
            .ToList();

        foreach (var marker in LogParser.CrashMarkers)
        foreach (var (file, lines) in files)
        {
            var index = lines.FindIndex(l => l.Contains(marker, StringComparison.Ordinal));
            if (index >= 0) return (file, index + 1, LogParser.CrashText(lines[index]));
        }

        return null;
    }

    private static List<string> ReadLines(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line) lines.Add(line);
        return lines;
    }

    private static void CopyIfWritten(string source, LogSession session)
    {
        if (!File.Exists(source) || File.GetLastWriteTime(source) < session.Started) return;
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var output = File.Create(Path.Combine(session.Folder, Path.GetFileName(source)));
        input.CopyTo(output);
    }

    private static void Prune(string root, int keep)
    {
        foreach (var old in Directory.EnumerateDirectories(root)
                     .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
                     .Skip(Math.Max(0, keep)))
        {
            try
            {
                Directory.Delete(old, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static LogSession? Read(string folder)
    {
        try
        {
            var session = JsonSerializer.Deserialize<LogSession>(File.ReadAllText(Path.Combine(folder, SessionFileName)), Options);
            if (session is not null) session.Folder = folder;
            return session;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static void Save(LogSession session) =>
        AtomicFile.WriteAllText(Path.Combine(session.Folder, SessionFileName), JsonSerializer.Serialize(session, Options));
}
