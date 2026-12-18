using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;
using KMRLauncherMvvm.ViewModels.Instances;

namespace KMRLauncherMvvm.Tests;

// Phase 8: launching through Proton (umu-run)
public class ProtonTests : TempFolderTest
{
    private string Build(string folder, string name, bool wineServer = false)
    {
        var dir = Path.Combine(Temp, folder, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "proton"), "");
        if (wineServer)
        {
            Directory.CreateDirectory(Path.Combine(dir, "files", "bin"));
            File.WriteAllText(Path.Combine(dir, "files", "bin", "wineserver"), "");
        }

        return dir;
    }

    private static readonly ProtonBuild[] Latest =
    [
        new(ProtonBuilds.GeLatest, "GE-Proton (latest)", ""),
        new(ProtonBuilds.UmuLatest, "UMU-Proton (latest)", "")
    ];

    // Finding builds

    [Fact]
    public void InstalledBuildsAreFoldersWithAProtonScriptNewestFirst()
    {
        Build("tools", "GE-Proton9-27");
        Build("tools", "GE-Proton10-25");
        Directory.CreateDirectory(Path.Combine(Temp, "tools", "LegacyRuntime"));

        var builds = ProtonBuilds.Installed([Path.Combine(Temp, "tools"), Path.Combine(Temp, "not-there")]);

        Assert.Equal(["GE-Proton10-25", "GE-Proton9-27"], builds.Select(b => b.Name));
        Assert.Equal(Path.Combine(Temp, "tools", "GE-Proton10-25"), builds[0].Value);
    }

    [Fact]
    public void ABuildSeenThroughASymlinkedFolderIsListedOnce()
    {
        Build("share/Steam/compatibilitytools.d", "proton-cachyos");
        Directory.CreateDirectory(Path.Combine(Temp, "dot-steam"));
        Directory.CreateSymbolicLink(Path.Combine(Temp, "dot-steam", "root"), Path.Combine(Temp, "share", "Steam"));

        var builds = ProtonBuilds.Installed([
            Path.Combine(Temp, "share", "Steam", "compatibilitytools.d"),
            Path.Combine(Temp, "dot-steam", "root", "compatibilitytools.d")
        ]);

        Assert.Single(builds);
    }

    [Fact]
    public void ChoicesStartWithTheLatestBuildsAndIncludeAddedFolders()
    {
        var mine = Build("tools", "proton-mine-1");

        var choices = ProtonBuilds.Choices([Path.Combine(Temp, "tools")]);

        Assert.Equal(["GE-Proton (latest)", "UMU-Proton (latest)"], choices.Take(2).Select(c => c.Name));
        Assert.Equal(mine, choices.Last().Value);
    }

    [Fact]
    public void BuildsAreGroupedByFolderInSearchOrder()
    {
        Build("steam", "Proton 9.0 (Beta)");
        Build("steam", "Proton - Experimental");
        Directory.CreateDirectory(Path.Combine(Temp, "steam", "Kerbal Space Program"));
        Build("tools", "GE-Proton10-25");

        var builds = ProtonBuilds.Installed([Path.Combine(Temp, "tools"), Path.Combine(Temp, "steam")]);

        Assert.Equal(["GE-Proton10-25", "Proton - Experimental", "Proton 9.0 (Beta)"], builds.Select(b => b.Name));
    }

    [Fact]
    public void AnAddedFolderCanBeOneBuild()
    {
        var single = Build("elsewhere", "my-proton");

        var builds = ProtonBuilds.Installed([single]);

        Assert.Equal(single, builds.Single().Value);
        Assert.Equal(1, ProtonBuilds.CountIn(single));
        Assert.Equal(1, ProtonBuilds.CountIn(Path.Combine(Temp, "elsewhere")));
        Assert.Equal(0, ProtonBuilds.CountIn(Path.Combine(Temp, "nothing")));
    }

    [Fact]
    public void SteamLibrariesComeFromLibraryFoldersVdf()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"/home/me/.local/share/Steam"
                    "label"		""
                }
                "1"
                {
                    "path"		"/mnt/games/SteamLibrary"
                }
            }
            """;

        Assert.Equal(["/home/me/.local/share/Steam", "/mnt/games/SteamLibrary"], ProtonBuilds.ParseLibraryFolders(vdf));
    }

    [Fact]
    public void OlderBuildsKeepWineserverInDist()
    {
        var build = Build("tools", "Proton 5.13");
        Directory.CreateDirectory(Path.Combine(build, "dist", "bin"));
        File.WriteAllText(Path.Combine(build, "dist", "bin", "wineserver"), "");

        Assert.Equal(Path.Combine(build, "dist", "bin", "wineserver"), ProtonBuilds.WineServer(build));
    }

    [Theory]
    [InlineData(ProtonBuilds.GeLatest, ProtonBuilds.GeLatest)]
    [InlineData(ProtonBuilds.UmuLatest, null)]
    [InlineData("/usr/share/steam/compatibilitytools.d/proton-cachyos",
        "/usr/share/steam/compatibilitytools.d/proton-cachyos")]
    public void ProtonPathIsLeftOutForUmuProton(string value, string? expected) =>
        Assert.Equal(expected, ProtonBuilds.ProtonPath(value));

    [Fact]
    public void ShortNamesForTheHeader()
    {
        Assert.Equal("GE-Proton", ProtonBuilds.ShortName(ProtonBuilds.GeLatest));
        Assert.Equal("proton-cachyos", ProtonBuilds.ShortName("/usr/share/steam/compatibilitytools.d/proton-cachyos/"));
        Assert.Equal("Proton · GE-Proton",
            InstanceTexts.Runner(new Instance("A", "/a", "1.12.5") { Runner = Runner.Proton }));
        Assert.Equal("Wine", InstanceTexts.Runner(new Instance("A", "/a", "1.12.5")));
    }

    [Fact]
    public void AnInstalledBuildThatIsGoneIsMissing()
    {
        var build = Build("tools", "GE-Proton10-25");

        Assert.False(ProtonBuilds.IsMissing(build));
        Assert.True(ProtonBuilds.IsMissing(Path.Combine(Temp, "tools", "GE-Proton8-1")));
        Assert.False(ProtonBuilds.IsMissing(ProtonBuilds.GeLatest));
    }

    [Fact]
    public void WineServerOfTheLatestBuildIsTheNewestDownloadedOne()
    {
        var tools = Path.Combine(Temp, "tools");
        Build("tools", "GE-Proton9-27", wineServer: true);
        var newest = Build("tools", "GE-Proton10-25", wineServer: true);
        var umu = Build("tools", "UMU-Proton-9.0-4e", wineServer: true);

        Assert.Equal(Path.Combine(newest, "files", "bin", "wineserver"), ProtonBuilds.WineServer(ProtonBuilds.GeLatest, tools));
        Assert.Equal(Path.Combine(umu, "files", "bin", "wineserver"), ProtonBuilds.WineServer(ProtonBuilds.UmuLatest, tools));
        Assert.Equal(Path.Combine(newest, "files", "bin", "wineserver"), ProtonBuilds.WineServer(newest, tools));
    }

    [Fact]
    public void NoWineServerBeforeTheFirstDownload() =>
        Assert.Null(ProtonBuilds.WineServer(ProtonBuilds.GeLatest, Path.Combine(Temp, "empty")));

    // Saved data

    [Fact]
    public void OldInstanceFilesLoadAsWine()
    {
        var root = Path.Combine(Temp, "old");
        Directory.CreateDirectory(Path.Combine(root, InstanceStore.FolderName));
        File.WriteAllText(Path.Combine(root, InstanceStore.FolderName, InstanceStore.InfoFileName),
            """{ "Name": "Old", "Version": "1.12.5" }""");
        File.WriteAllText(Path.Combine(root, InstanceStore.FolderName, InstanceStore.ModsFileName), "{}");

        var instance = InstanceStore.Load(root);

        Assert.Equal(Runner.Wine, instance.Runner);
        Assert.Equal(ProtonBuilds.GeLatest, instance.ProtonVersion);
    }

    [Fact]
    public void RunnerAndProtonVersionAreSaved()
    {
        var root = Path.Combine(Temp, "rp1");
        Directory.CreateDirectory(root);
        InstanceStore.Save(new Instance("RP-1", root, "1.12.5")
        {
            Runner = Runner.Proton,
            ProtonVersion = "/usr/share/steam/compatibilitytools.d/proton-cachyos"
        });

        var json = File.ReadAllText(Path.Combine(root, InstanceStore.FolderName, InstanceStore.InfoFileName));
        var loaded = InstanceStore.Load(root);

        Assert.Contains("\"Runner\": \"Proton\"", json);
        Assert.Equal(Runner.Proton, loaded.Runner);
        Assert.Equal("/usr/share/steam/compatibilitytools.d/proton-cachyos", loaded.ProtonVersion);
    }

    // Settings tab

    private static (InstanceSettingsViewModel vm, Instance instance, List<(Instance, bool)> saves) Tab(
        string? prefix = null, Runner runner = Runner.Wine, string protonVersion = ProtonBuilds.GeLatest)
    {
        prefix ??= Path.Combine(WinePrefixes.Root, "rp1");
        var instance = new Instance("RP-1", "/games/rp1", "1.12.5")
        {
            PrefixPath = prefix,
            Runner = runner,
            ProtonVersion = protonVersion
        };
        var saves = new List<(Instance, bool)>();
        var vm = new InstanceSettingsViewModel(instance, [instance], (i, reset) => saves.Add((i, reset)), Latest);
        return (vm, instance, saves);
    }

    [Fact]
    public void SwitchingToProtonIsOneChangeWithAWarning()
    {
        var (vm, _, _) = Tab();

        vm.IsProton = true;

        Assert.True(vm.HasChanges);
        Assert.Equal("1 unsaved change", vm.ChangesText);
        Assert.StartsWith("Saving deletes the prefix", vm.RunnerWarning);
    }

    [Fact]
    public void APrefixKmrDidntMakeIsKept()
    {
        var (vm, _, _) = Tab("/home/me/my-prefix");

        vm.IsProton = true;

        Assert.StartsWith("The prefix in /home/me/my-prefix wasn't made by KMR", vm.RunnerWarning);
    }

    [Fact]
    public void SavingTellsThePageToResetThePrefix()
    {
        var (vm, instance, saves) = Tab();

        vm.IsProton = true;
        vm.SelectedProton = Latest[1];
        vm.SaveCommand.Execute(null);

        Assert.Equal(Runner.Proton, instance.Runner);
        Assert.Equal(ProtonBuilds.UmuLatest, instance.ProtonVersion);
        Assert.Equal([(instance, true)], saves);
        Assert.Null(vm.RunnerWarning);
        Assert.False(vm.HasChanges);
    }

    [Fact]
    public void ChangingOnlyTheProtonVersionKeepsThePrefix()
    {
        var (vm, instance, saves) = Tab(runner: Runner.Proton);

        vm.SelectedProton = Latest[1];
        vm.SaveCommand.Execute(null);

        Assert.Equal([(instance, false)], saves);
    }

    [Fact]
    public void ARunnerChangeCantBeSavedWhileKspRuns()
    {
        var (vm, _, _) = Tab();
        vm.IsGameRunning = true;

        vm.IsProton = true;

        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.Equal("Close KSP before you save a runner change.", vm.RunnerWarning);

        vm.IsProton = false;
        vm.LaunchArguments = "-popupwindow";
        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public void RevertBringsTheRunnerBack()
    {
        var (vm, _, _) = Tab(runner: Runner.Proton);

        vm.IsProton = false;
        vm.RevertCommand.Execute(null);

        Assert.True(vm.IsProton);
        Assert.False(vm.HasChanges);
    }

    [Fact]
    public void AMissingBuildStaysPickable()
    {
        var (vm, _, _) = Tab(runner: Runner.Proton, protonVersion: "/gone/GE-Proton8-1");

        Assert.Equal("GE-Proton8-1 (missing)", vm.ProtonText);
        Assert.Equal(3, vm.ProtonChoices.Count);
        Assert.False(vm.HasChanges);
    }
}
