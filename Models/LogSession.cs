using System;
using System.Text.Json.Serialization;

namespace KMRLauncherMvvm.Models;

[JsonConverter(typeof(JsonStringEnumConverter<SessionStatus>))]
public enum SessionStatus
{
    Running,
    DidntStart,
    Crashed,
    Stopped,
    Exited
}

public enum LogFile
{
    Ksp,
    Player,
    Launch
}

public class LogSession
{
    public DateTime Started { get; set; }
    public DateTime? KspStarted { get; set; }
    public DateTime? Ended { get; set; }
    public Runner Runner { get; set; }
    public SessionStatus Status { get; set; }
    public int? ExitCode { get; set; }
    public string? Error { get; set; }
    public string? CrashText { get; set; }
    public LogFile? CrashFile { get; set; }
    public int? CrashLine { get; set; }

    [JsonIgnore] public string Folder { get; set; } = "";
    [JsonIgnore] public string Name => System.IO.Path.GetFileName(Folder);

    [JsonIgnore]
    public TimeSpan Duration => (KspStarted ?? (Status == SessionStatus.Running ? Started : null)) is { } started
        ? (Ended ?? DateTime.Now) - started
        : TimeSpan.Zero;
}

public record SessionEnd(DateTime Ended, DateTime? KspStarted, int? ExitCode, bool Stopped, string? Error);
