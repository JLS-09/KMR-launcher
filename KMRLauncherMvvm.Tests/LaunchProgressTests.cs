using KMRLauncherMvvm.Services;

namespace KMRLauncherMvvm.Tests;

// Phase 8: what the Running card shows while umu-run downloads and starts KSP
public class LaunchProgressTests : TempFolderTest
{
    private static readonly DateTime T0 = new(2026, 12, 18, 20, 0, 0);

    [Theory]
    [InlineData("INFO: Setting up Unified Launcher for Windows Games on Linux...", "Setting up umu-launcher (first launch)")]
    [InlineData("INFO: Downloading SteamLinuxRuntime_sniper.tar.xz (latest), please wait...", "Downloading the Steam Runtime")]
    [InlineData("INFO: Downloading GE-Proton10-25.tar.gz...", "Downloading GE-Proton10-25")]
    [InlineData("INFO: Found 'GE-Proton10-25.tar.gz.parts' in cache, resuming...", "Resuming the download of GE-Proton10-25.tar.gz.parts")]
    [InlineData("INFO: Extracting GE-Proton10-25.tar.gz...", "Unpacking GE-Proton10-25")]
    [InlineData("INFO: Verifying integrity of SteamLinuxRuntime_sniper...", "Checking the Steam Runtime")]
    [InlineData("INFO: Connection broken, trying to resume GE-Proton10-25.tar.gz (retry 1)", "Connection lost, resuming the download")]
    [InlineData("INFO: GE-Proton10-25 is up to date", UmuStatus.StartingKsp)]
    [InlineData("INFO: Using GE-Proton10-25", UmuStatus.StartingKsp)]
    [InlineData("INFO: /tmp/x/GE-Proton10-25 -> /home/me/.local/share/Steam/compatibilitytools.d", UmuStatus.StartingKsp)]
    [InlineData("[umu.umu_proton:410] INFO: Extracting GE-Proton10-25.tar.gz...", "Unpacking GE-Proton10-25")]
    public void UmuLinesBecomeSteps(string line, string expected) => Assert.Equal(expected, UmuStatus.Step(line));

    [Theory]
    [InlineData("INFO: Downloading GE-Proton10-25.sha512sum...")]
    [InlineData("INFO: GE-Proton10-25.tar.gz: SHA512 is OK")]
    [InlineData("err:module:import_dll Library steam_api64.dll not found")]
    [InlineData("fsync: up and running.")]
    public void OtherLinesDontChangeTheStep(string line) => Assert.Null(UmuStatus.Step(line));

    [Fact]
    public void ErrorsAreKept() =>
        Assert.Equal("Aborting Proton install due to network error",
            UmuStatus.Error("ERROR: Aborting Proton install due to network error"));

    [Theory]
    [InlineData(@"Z:\home\me\KMR\instances\rp1\KSP_x64.exe", true)]
    [InlineData(@"C:\KSP\ksp_x64.EXE", true)]
    [InlineData("/home/me/KMR/instances/rp1/KSP_x64.exe", false)]
    [InlineData("/usr/bin/python3", false)]
    public void KspIsTheWindowsProcess(string program, bool expected) =>
        Assert.Equal(expected, KspProcess.IsKsp(program));

    [Fact]
    public void KspIsFoundInProc()
    {
        void Proc(string pid, string commandLine)
        {
            Directory.CreateDirectory(Path.Combine(Temp, pid));
            File.WriteAllText(Path.Combine(Temp, pid, "cmdline"), commandLine);
        }

        Directory.CreateDirectory(Path.Combine(Temp, "self"));
        Proc("100", "python3\0/usr/bin/umu-run\0/home/me/rp1/KSP_x64.exe\0");
        Assert.False(KspProcess.IsRunning(Temp));

        Proc("200", "Z:\\home\\me\\rp1\\KSP_x64.exe\0-popupwindow\0");
        Assert.True(KspProcess.IsRunning(Temp));
    }

    [Fact]
    public void StepsFollowUmuUntilKspRuns()
    {
        var progress = new LaunchProgress(UmuStatus.StartingUmu, T0);

        Assert.True(progress.OnLine("INFO: Downloading GE-Proton10-25.tar.gz...", T0.AddSeconds(2)));
        Assert.False(progress.OnLine("INFO: Downloading GE-Proton10-25.tar.gz...", T0.AddSeconds(3)));
        Assert.False(progress.Check(kspRunning: false, T0.AddMinutes(5)));
        Assert.Equal("Downloading GE-Proton10-25", progress.Step);

        Assert.True(progress.Check(kspRunning: true, T0.AddMinutes(6)));
        Assert.Null(progress.Step);
        Assert.Equal(T0.AddMinutes(6), progress.KspStartedAt);
        Assert.False(progress.OnLine("INFO: Using GE-Proton10-25", T0.AddMinutes(7)));
    }

    [Fact]
    public void WaitingStepsGiveUpAfterTheFallback()
    {
        var progress = new LaunchProgress(UmuStatus.StartingUmu, T0);
        progress.OnLine("INFO: GE-Proton10-25 is up to date", T0.AddSeconds(5));

        Assert.False(progress.Check(false, T0.AddSeconds(60)));
        Assert.True(progress.Check(false, T0.AddSeconds(5) + LaunchProgress.Fallback));
        Assert.Null(progress.Step);
    }

    [Fact]
    public void AnErrorBeforeKspStartsIsKept()
    {
        var progress = new LaunchProgress(UmuStatus.StartingUmu, T0);
        progress.OnLine("INFO: Downloading GE-Proton10-25.tar.gz...", T0);
        progress.OnLine("ERROR: Aborting Proton install due to network error", T0.AddSeconds(30));

        Assert.Equal("Aborting Proton install due to network error", progress.Error);
        Assert.Null(progress.KspStartedAt);
    }
}
