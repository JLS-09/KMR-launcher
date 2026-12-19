using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;

namespace KMRLauncherMvvm.Tests;

public class LogParserTests
{
    [Theory]
    [InlineData("[LOG 21:14:02.118] Load(Assembly): Kopernicus", LogLevel.Log)]
    [InlineData("[WRN 21:14:31.502] [ModuleManager] Patch applied to 0 parts", LogLevel.Warning)]
    [InlineData("[ERR 21:14:48.117] [Kopernicus] Failed to load texture", LogLevel.Error)]
    [InlineData("[EXC 22:03:57.391] NullReferenceException: Object reference not set", LogLevel.Error)]
    public void KspLogLevelsComeFromThePrefix(string raw, LogLevel level)
    {
        var line = LogParser.Parse(raw, 1, LogFile.Ksp, null);

        Assert.Equal(level, line.Level);
        Assert.False(line.IsContinuation);
        Assert.StartsWith("[2", line.Text);
        Assert.DoesNotContain("LOG ", line.Text);
    }

    [Fact]
    public void KspLogLinesWithoutAPrefixContinueTheEntryBefore()
    {
        var exception = LogParser.Parse("[EXC 22:03:57.391] NullReferenceException", 1, LogFile.Ksp, null);
        exception.Mod = "Kopernicus";

        var stack = LogParser.Parse("  at Kopernicus.RuntimeUtility.OnVesselChange ()", 2, LogFile.Ksp, exception);

        Assert.True(stack.IsContinuation);
        Assert.Equal(LogLevel.Error, stack.Level);
        Assert.Equal("", stack.LevelText);
        Assert.Equal("Kopernicus", stack.Mod);
    }

    [Theory]
    [InlineData("0024:err:module:import_dll Library d3d11.dll not found", LogLevel.Error)]
    [InlineData("fixme:ntdll:NtQuerySystemInformation info_class", LogLevel.Warning)]
    [InlineData("0130:warn:seh:dispatch_exception", LogLevel.Warning)]
    [InlineData("umu-launcher: ERROR: GE-Proton download failed", LogLevel.Error)]
    [InlineData("Initialize engine version: 2019.4.18f1", LogLevel.Log)]
    public void WineAndUmuLinesGetLevels(string raw, LogLevel level) =>
        Assert.Equal(level, LogParser.Parse(raw, 1, LogFile.Launch, null).Level);

    [Theory]
    [InlineData("wine: Unhandled page fault on read access to 000000000000257F at address 00006FFFF2A1")]
    [InlineData("Crash!!!")]
    [InlineData("KSP_x64.exe caused an Access Violation (0xc0000005)")]
    public void CrashLinesAreErrors(string raw)
    {
        var line = LogParser.Parse(raw, 7, LogFile.Player, null);

        Assert.True(line.IsCrash);
        Assert.Equal(LogLevel.Error, line.Level);
    }

    [Fact]
    public void CrashTextDropsTheWinePrefix() =>
        Assert.Equal("Unhandled page fault on read access to 000000000000257F",
            LogParser.CrashText("wine: Unhandled page fault on read access to 000000000000257F"));
}

public class ModIndexTests
{
    private static readonly ModIndex Index = new(
        [("Kopernicus", "Kopernicus Planetary System Modifier"), ("RSS-Textures", "Real Solar System Textures"),
            ("ModuleManager", null)],
        [
            ("RSS-Textures", ["GameData/RSS-Textures/EarthColor.dds", "GameData/RSS-Textures/PluginData/a.dds"]),
            ("Kopernicus", ["GameData/Kopernicus/Plugins/Kopernicus.dll", "GameData/Shared/k.cfg"]),
            ("ModuleManager", ["GameData/ModuleManager.4.2.3.dll", "GameData/Shared/m.cfg"])
        ]);

    [Theory]
    [InlineData("Kopernicus", "Kopernicus")]
    [InlineData("kopernicus", "Kopernicus")]
    [InlineData("Module Manager", "ModuleManager")]
    [InlineData("Real Solar System Textures", "RSS-Textures")]
    [InlineData("Waterfall", null)]
    public void TagsMatchIdentifiersAndNames(string tag, string? expected) => Assert.Equal(expected, Index.ByTag(tag));

    [Theory]
    [InlineData("RSS-Textures/EarthColor.dds", "RSS-Textures")]
    [InlineData("RSS-Textures/Missing/Other.dds", "RSS-Textures")]
    [InlineData("Kopernicus/Plugins/Kopernicus.dll", "Kopernicus")]
    [InlineData("Shared/k.cfg", null)]
    [InlineData("Unknown/file.cfg", null)]
    public void PathsMatchTheOwningModsFolder(string path, string? expected) =>
        Assert.Equal(expected, Index.ByPath(path));

    [Theory]
    [InlineData("[ERR 21:14:48.117] [Kopernicus] Failed to load texture", "Kopernicus")]
    [InlineData("[ERR 21:14:48.118] Could not find file \"GameData/RSS-Textures/EarthColor.dds\"", "RSS-Textures")]
    [InlineData("[ERR 22:03:57.391] Something went wrong", null)]
    public void ErrorsAreMatchedToMods(string raw, string? expected) =>
        Assert.Equal(expected, LogParser.ModOf(LogParser.Parse(raw, 1, LogFile.Ksp, null), Index));
}

public class LogDocumentTests : TempFolderTest
{
    [Fact]
    public void ALiveDocumentOnlyReadsWholeLinesAndKeepsGoing()
    {
        Directory.CreateDirectory(Temp);
        var path = Path.Combine(Temp, "KSP.log");
        File.WriteAllText(path, "[LOG 10:00:00.000] one\n[ERR 10:00:01.000] [Kopernicus] tw");
        var document = new LogDocument(path, LogFile.Ksp, new ModIndex([("Kopernicus", null)], []));

        var first = document.ReadMore(final: false);
        File.AppendAllText(path, "o\n  at stack\n");
        var second = document.ReadMore(final: false);

        Assert.Single(first);
        Assert.Equal(2, second.Count);
        Assert.Equal("Kopernicus", second[0].Mod);
        Assert.True(second[1].IsContinuation);
        Assert.Equal([1, 2, 3], document.Lines.Select(l => l.Number));
    }

    [Fact]
    public void AFileThatGotShorterIsReadAgain()
    {
        Directory.CreateDirectory(Temp);
        var path = Path.Combine(Temp, "KSP.log");
        File.WriteAllText(path, "a\nb\nc\n");
        var document = LogDocument.ReadAll(path, LogFile.Ksp, ModIndex.Empty);

        File.WriteAllText(path, "new\n");
        document.ReadMore(final: true);

        Assert.True(document.WasReset);
        Assert.Equal("new", Assert.Single(document.Lines).Raw);
    }
}

public class LogStoreTests : TempFolderTest
{
    private Instance NewInstance()
    {
        var root = Path.Combine(Temp, "rp1");
        Directory.CreateDirectory(root);
        return new Instance("RP-1", root, "1.12.5") { PrefixPath = Path.Combine(Temp, "prefix"), Runner = Runner.Proton };
    }

    private static string PlayerLog(Instance instance)
    {
        var folder = Path.Combine(instance.PrefixPath, "drive_c", "users", "steamuser", "AppData", "LocalLow", "Squad",
            "Kerbal Space Program");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "Player.log");
    }

    [Fact]
    public void EachLaunchGetsItsOwnFolderNewestFirst()
    {
        var store = new LogStore();
        var instance = NewInstance();

        var first = store.Start(instance, new DateTime(2026, 12, 18, 21, 14, 0), 20);
        store.Finish(instance, first, new SessionEnd(new DateTime(2026, 12, 18, 22, 0, 0), null, 0, false, null));
        var second = store.Start(instance, new DateTime(2026, 12, 18, 21, 14, 30), 20);

        Assert.Equal("2026-12-18-2114", first.Name);
        Assert.Equal("2026-12-18-2114-2", second.Name);
        var listed = store.List(instance);
        Assert.Equal([second.Name, first.Name], listed.Select(s => s.Name));
        Assert.Equal(SessionStatus.Running, listed[0].Status);
        Assert.Equal(Runner.Proton, listed[0].Runner);
    }

    [Fact]
    public void OldLaunchesAreRemovedWhenANewOneStarts()
    {
        var store = new LogStore();
        var instance = NewInstance();
        for (var day = 1; day <= 4; day++)
        {
            var session = store.Start(instance, new DateTime(2026, 12, day, 20, 0, 0), 3);
            store.Finish(instance, session, new SessionEnd(new DateTime(2026, 12, day, 21, 0, 0), null, 0, false, null));
        }

        Assert.Equal(["2026-12-04-2000", "2026-12-03-2000", "2026-12-02-2000"], store.List(instance).Select(s => s.Name));
    }

    [Fact]
    public void KeepingZeroMeansKeepEverything()
    {
        var store = new LogStore();
        var instance = NewInstance();
        for (var day = 1; day <= 4; day++) store.Start(instance, new DateTime(2026, 12, day, 20, 0, 0), 0);

        Assert.Equal(4, store.List(instance).Count);
    }

    [Fact]
    public void ARunningSessionFromAnEarlierRunOfTheLauncherShowsAsExited()
    {
        var instance = NewInstance();
        new LogStore().Start(instance, new DateTime(2026, 12, 18, 21, 14, 0), 20);

        Assert.Equal(SessionStatus.Exited, Assert.Single(new LogStore().List(instance)).Status);
    }

    [Fact]
    public void LogsWrittenDuringTheSessionAreCopiedAndACrashIsFound()
    {
        var store = new LogStore();
        var instance = NewInstance();
        var started = DateTime.Now.AddMinutes(-1);
        var session = store.Start(instance, started, 20);
        File.WriteAllText(Path.Combine(instance.RootPath, "KSP.log"), "[LOG 10:00:00.000] hello\n");
        File.WriteAllText(PlayerLog(instance), "line\nKSP_x64.exe caused an Access Violation (0xc0000005)\nCrash!!!\n");

        store.Finish(instance, session, new SessionEnd(DateTime.Now, started.AddSeconds(30), 0, false, null));

        Assert.True(File.Exists(Path.Combine(session.Folder, "KSP.log")));
        Assert.True(File.Exists(Path.Combine(session.Folder, "Player.log")));
        var listed = Assert.Single(store.List(instance));
        Assert.Equal(SessionStatus.Crashed, listed.Status);
        Assert.Equal(LogFile.Player, listed.CrashFile);
        Assert.Equal(2, listed.CrashLine);
        Assert.Equal("KSP_x64.exe caused an Access Violation (0xc0000005)", listed.CrashText);
        Assert.Null(store.Current);
    }

    [Fact]
    public void LogsFromAnEarlierLaunchAreNotCopied()
    {
        var store = new LogStore();
        var instance = NewInstance();
        var ksp = Path.Combine(instance.RootPath, "KSP.log");
        File.WriteAllText(ksp, "old\n");
        File.SetLastWriteTime(ksp, DateTime.Now.AddDays(-1));
        var session = store.Start(instance, DateTime.Now, 20);

        store.Finish(instance, session, new SessionEnd(DateTime.Now, null, 1, false, "umu-run: GE-Proton download failed"));

        Assert.False(File.Exists(Path.Combine(session.Folder, "KSP.log")));
        var listed = Assert.Single(store.List(instance));
        Assert.Equal(SessionStatus.DidntStart, listed.Status);
        Assert.Equal("umu-run: GE-Proton download failed", listed.Error);
    }

    [Theory]
    [InlineData(true, 137, SessionStatus.Stopped)]
    [InlineData(false, 0, SessionStatus.Exited)]
    [InlineData(false, 3, SessionStatus.Crashed)]
    public void TheStatusFollowsHowKspEnded(bool stopped, int exitCode, SessionStatus expected)
    {
        var store = new LogStore();
        var instance = NewInstance();
        var started = DateTime.Now;
        var session = store.Start(instance, started, 20);
        using (var output = LogStore.OpenLaunchLog(session)) output.WriteLine("wine: Unhandled page fault on read access");
        if (!stopped) File.WriteAllText(Path.Combine(session.Folder, "launch.log"), "all good\n");

        store.Finish(instance, session, new SessionEnd(started.AddMinutes(72), started, exitCode, stopped, null));

        var listed = Assert.Single(store.List(instance));
        Assert.Equal(expected, listed.Status);
        Assert.Equal(TimeSpan.FromMinutes(72), listed.Duration);
        if (expected == SessionStatus.Crashed) Assert.Equal("KSP exited with code 3", listed.CrashText);
    }
}

public class GameSessionLogTests : TempFolderTest
{
    [Fact]
    public async Task ALaunchThatFailsIsKeptAsDidntStartWithItsError()
    {
        var service = new InstanceService(Path.Combine(Temp, "config", "settings.json"));
        var root = Path.Combine(Temp, "rp1");
        Directory.CreateDirectory(root);
        var instance = new Instance("RP-1", root, "1.12.5")
        {
            PrefixPath = Path.Combine(Temp, "prefix"),
            Runner = Runner.Proton,
            ProtonVersion = Path.Combine(Temp, "gone", "GE-Proton8-1")
        };
        var logs = new LogStore();
        var session = new GameSessionService(service, logs);

        await Assert.ThrowsAsync<InvalidOperationException>(() => session.LaunchAsync(instance));

        var listed = Assert.Single(logs.List(instance));
        Assert.Equal(SessionStatus.DidntStart, listed.Status);
        Assert.NotNull(listed.Error);
        Assert.StartsWith("KMR: ", File.ReadAllText(Path.Combine(listed.Folder, "launch.log")));
    }
}

public class GameSessionWithoutLogsTests : TempFolderTest
{
    [Fact]
    public async Task ALaunchStillRunsWhenItsLogsCantBeWritten()
    {
        var service = new InstanceService(Path.Combine(Temp, "config", "settings.json"));
        var root = Path.Combine(Temp, "rp1");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, ".kmr"), "a file where the data folder should be");
        var instance = new Instance("RP-1", root, "1.12.5")
        {
            PrefixPath = Path.Combine(Temp, "prefix"),
            Runner = Runner.Proton,
            ProtonVersion = Path.Combine(Temp, "gone", "GE-Proton8-1")
        };
        var session = new GameSessionService(service, new LogStore());

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => session.LaunchAsync(instance));

        Assert.Contains("Proton", thrown.Message);
        Assert.False(session.IsRunning);
    }
}
