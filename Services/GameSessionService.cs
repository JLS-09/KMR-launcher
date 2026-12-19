using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using KMRLauncherMvvm.Models;

namespace KMRLauncherMvvm.Services;

public class GameSessionService(InstanceService instances)
{
    public Instance? Running { get; private set; }
    public DateTime StartedAt { get; private set; }
    public string? Step { get; private set; }
    public bool IsRunning => Running is not null;
    public bool IsStarting => Step is not null;

    private Process? _process;
    private string? _protonVersion;
    private SynchronizationContext? _context;

    public event Action? Changed;
    public event Action<Instance, string>? LaunchFailed;

    public async Task LaunchAsync(Instance instance, bool reportErrors = false)
    {
        if (IsRunning) return;

        _context = SynchronizationContext.Current;
        Running = instance;
        StartedAt = DateTime.Now;
        Step = instance.Runner == Runner.Proton ? UmuStatus.StartingUmu : UmuStatus.StartingKsp;
        Changed?.Invoke();

        try
        {
            await RunAsync(instance, Step);
        }
        catch (Exception e) when (reportErrors)
        {
            LaunchFailed?.Invoke(instance, e.Message);
        }
        finally
        {
            _process = null;
            Running = null;
            Step = null;
            Changed?.Invoke();
        }
    }

    private async Task RunAsync(Instance instance, string firstStep)
    {
        if (string.IsNullOrWhiteSpace(instance.PrefixPath))
            instance.PrefixPath = WinePrefixes.DefaultFor(instance, instances.Instances);

        var exe = Path.Combine(instance.RootPath, KspProcess.ExeName);
        var args = Instance.SplitArguments(instance.LaunchArguments);
        var debug = instances.Settings.WineDebug;
        var proton = instance.Runner == Runner.Proton;

        var process = proton
            ? WineLauncher.LaunchProton(instance.PrefixPath, exe, instance.ProtonVersion, args, debug)
            : WineLauncher.Launch(instance.PrefixPath, exe, args, debug);
        _process = process;
        _protonVersion = proton ? instance.ProtonVersion : null;

        var progress = new LaunchProgress(firstStep, DateTime.Now);

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null) Console.WriteLine(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            Console.Error.WriteLine(e.Data);
            bool changed;
            lock (progress) changed = progress.OnLine(e.Data, DateTime.Now);
            if (changed) Show(process, progress);
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var watching = new CancellationTokenSource();
        _ = WatchForKspAsync(process, progress, watching.Token);

        await process.WaitForExitAsync();
        await watching.CancelAsync();

        DateTime? kspStarted;
        string? error;
        lock (progress) (kspStarted, error) = (progress.KspStartedAt, progress.Error);

        if (kspStarted is { } started) instances.RecordPlay(instance, started, process.ExitTime);
        else if (error is not null) throw new InvalidOperationException(error);
    }

    private async Task WatchForKspAsync(Process process, LaunchProgress progress, CancellationToken cancel)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancel);
                var running = KspProcess.IsRunning();
                bool changed;
                lock (progress) changed = progress.Check(running, DateTime.Now);
                if (!changed) continue;

                Show(process, progress);
                return;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void Show(Process process, LaunchProgress progress)
    {
        string? step;
        DateTime? started;
        lock (progress) (step, started) = (progress.Step, progress.KspStartedAt);

        void Apply()
        {
            if (_process != process) return;
            Step = step;
            if (started is { } at) StartedAt = at;
            Changed?.Invoke();
        }

        if (_context is { } context) context.Post(_ => Apply(), null);
        else Apply();
    }

    public void Stop()
    {
        if (_process is { } process && Running is { } instance)
            WineLauncher.Stop(process, instance.PrefixPath,
                _protonVersion is null ? null : ProtonBuilds.WineServer(_protonVersion) ?? "");
    }
}
