using System;

namespace KMRLauncherMvvm.Services;

public class LaunchProgress(string firstStep, DateTime now)
{
    public static readonly TimeSpan Fallback = TimeSpan.FromSeconds(90);

    public string? Step { get; private set; } = firstStep;
    public string? Error { get; private set; }
    public DateTime? KspStartedAt { get; private set; }

    private DateTime _stepSince = now;

    public bool OnLine(string line, DateTime now)
    {
        if (UmuStatus.Error(line) is { } error) Error = error;
        if (Step is null || UmuStatus.Step(line) is not { } step || step == Step) return false;

        Step = step;
        _stepSince = now;
        return true;
    }

    public bool Check(bool kspRunning, DateTime now)
    {
        if (Step is null) return false;

        var waiting = Step is UmuStatus.StartingKsp or UmuStatus.StartingUmu;
        if (!kspRunning && !(waiting && now - _stepSince >= Fallback)) return false;

        Step = null;
        KspStartedAt = now;
        return true;
    }
}
