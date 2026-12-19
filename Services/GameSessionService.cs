using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using KMRLauncherMvvm.Models;

namespace KMRLauncherMvvm.Services;

public class GameSessionService(InstanceService instances, LogStore logs)
{
    public Instance? Running { get; private set; }
    public DateTime StartedAt { get; private set; }
    public string? Step { get; private set; }
    public bool IsRunning => Running is not null;
    public bool IsStarting => Step is not null;

    private Process? _process;
    private string? _protonVersion;
    private bool _stopped;
    private SynchronizationContext? _context;

    public event Action? Changed;
    public event Action<Instance, string>? LaunchFailed;

    public async Task LaunchAsync(Instance instance, bool reportErrors = false)
    {
        if (IsRunning) return;

        _context = SynchronizationContext.Current;
        _stopped = false;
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

        LogSession? session = null;
        StreamWriter? output = null;
        try
        {
            session = logs.Start(instance, DateTime.Now, instances.Settings.KeepLogs);
            output = LogStore.OpenLaunchLog(session);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Couldn't write the launch's logs: {e.Message}");
        }

        var outputLock = new object();
        var progress = new LaunchProgress(firstStep, DateTime.Now);
        int? exitCode = null;
        string? error = null;
        var closed = false;

        void Write(string line)
        {
            lock (outputLock)
            {
                if (!closed) output?.WriteLine(line);
            }
        }

        try
        {
            var process = proton
                ? WineLauncher.LaunchProton(instance.PrefixPath, exe, instance.ProtonVersion, args, debug)
                : WineLauncher.Launch(instance.PrefixPath, exe, args, debug);
            _process = process;
            _protonVersion = proton ? instance.ProtonVersion : null;

            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                Console.WriteLine(e.Data);
                Write(e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                Console.Error.WriteLine(e.Data);
                Write(e.Data);
                bool changed;
                lock (progress) changed = progress.OnLine(e.Data, DateTime.Now);
                if (changed) Show(process, progress);
            };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var watching = new CancellationTokenSource();
            _ = WatchForKspAsync(process, progress, watching.Token, instance, session);

            await process.WaitForExitAsync();
            await watching.CancelAsync();
            exitCode = process.ExitCode;

            DateTime? kspStarted;
            lock (progress) (kspStarted, error) = (progress.KspStartedAt, progress.Error);

            if (kspStarted is { } started) instances.RecordPlay(instance, started, process.ExitTime);
            else if (error is not null) throw new InvalidOperationException(error);
        }
        catch (Exception e)
        {
            if (error is null)
            {
                error = e.Message;
                Write($"KMR: {e.Message}");
            }

            throw;
        }
        finally
        {
            lock (outputLock)
            {
                closed = true;
                output?.Dispose();
            }

            DateTime? kspStarted;
            lock (progress) kspStarted = progress.KspStartedAt;
            try
            {
                if (session is not null)
                    logs.Finish(instance, session, new SessionEnd(DateTime.Now, kspStarted, exitCode, _stopped, error));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private async Task WatchForKspAsync(Process process, LaunchProgress progress, CancellationToken cancel,
        Instance instance, LogSession? session)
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
                DateTime? started;
                lock (progress) started = progress.KspStartedAt;
                if (started is { } at && session is not null) logs.KspStarted(instance, session, at);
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
        if (_process is not { } process || Running is not { } instance) return;

        _stopped = true;
        WineLauncher.Stop(process, instance.PrefixPath,
            _protonVersion is null ? null : ProtonBuilds.WineServer(_protonVersion) ?? "");
    }
}
