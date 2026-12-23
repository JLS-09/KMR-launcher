using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;

namespace KMRLauncherMvvm.ViewModels.Instances;

public partial class InstanceSettingsViewModel : ObservableObject
{
    private readonly IReadOnlyList<Instance> _instances;
    private readonly Action<Instance, bool>? _save;
    private Snapshot _saved;

    public string RootPath { get; }
    public string FolderText { get; }
    public string DefaultPrefix { get; }
    public CompatibleVersionsViewModel Versions { get; }
    public IReadOnlyList<ProtonBuild> ProtonChoices { get; }
    public bool UmuFound { get; } = WineLauncher.FindOnPath("umu-run") is not null;

    [ObservableProperty] private string _name;
    [ObservableProperty] private bool _isPrimary;
    [ObservableProperty] private string _prefix;
    [ObservableProperty] private string _launchArguments;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsWine), nameof(ShowUmuMissing))] private bool _isProton;
    [ObservableProperty] private string _protonVersion;
    [ObservableProperty] private string _protonText = "";
    [ObservableProperty] private ProtonBuild? _selectedProton;
    [ObservableProperty] private string? _runnerWarning;
    [ObservableProperty] private bool _isGameRunning;
    [ObservableProperty] private string _changesText = "";
    [ObservableProperty] private string? _nameError;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(RevertCommand))]
    private bool _hasChanges;

    public bool IsWine => !IsProton;
    public bool ShowUmuMissing => IsProton && !UmuFound;

    public InstanceSettingsViewModel(Instance instance, IReadOnlyList<Instance> allInstances,
        Action<Instance, bool>? save = null, IReadOnlyList<ProtonBuild>? protonChoices = null)
    {
        _instances = allInstances;
        _save = save;
        RootPath = instance.RootPath;
        FolderText = InstanceTexts.ShortPath(instance.RootPath);
        DefaultPrefix = InstanceTexts.ShortPath(WinePrefixes.DefaultFor(instance, allInstances));

        _saved = new Snapshot(instance.Name, instance.IsPrimary, Expanded(instance.PrefixPath),
            instance.LaunchArguments, [.. instance.CompatibleKspVersions], instance.Runner, instance.ProtonVersion);
        _name = instance.Name;
        _isPrimary = instance.IsPrimary;
        _prefix = InstanceTexts.ShortPath(instance.PrefixPath);
        _launchArguments = instance.LaunchArguments;
        _isProton = instance.Runner == Runner.Proton;
        _protonVersion = instance.ProtonVersion;

        var choices = protonChoices ?? ProtonBuilds.Choices();
        ProtonChoices = choices.Any(c => c.Value == instance.ProtonVersion)
            ? choices
            : [.. choices, new ProtonBuild(instance.ProtonVersion,
                $"{ProtonBuilds.ShortName(instance.ProtonVersion)} (missing)", instance.ProtonVersion)];
        _selectedProton = ProtonChoices.First(c => c.Value == instance.ProtonVersion);

        Versions = new CompatibleVersionsViewModel(instance.Version, _saved.Compatible);
        Versions.Changed += Recount;

        Recount();
    }

    partial void OnNameChanged(string value) => Recount();
    partial void OnIsPrimaryChanged(bool value) => Recount();
    partial void OnPrefixChanged(string value) => Recount();
    partial void OnLaunchArgumentsChanged(string value) => Recount();
    partial void OnIsProtonChanged(bool value) => Recount();
    partial void OnProtonVersionChanged(string value)
    {
        SelectedProton = ProtonChoices.FirstOrDefault(c => c.Value == value);
        Recount();
    }

    partial void OnSelectedProtonChanged(ProtonBuild? value)
    {
        if (value is not null) ProtonVersion = value.Value;
    }
    partial void OnIsGameRunningChanged(bool value) => Recount();

    [RelayCommand]
    private void SetRunner(Runner runner) => IsProton = runner == Runner.Proton;
    
    private Runner RunnerToSave => IsProton ? Runner.Proton : Runner.Wine;
    public bool RunnerChanged => RunnerToSave != _saved.Runner;

    private string PrefixToSave => Prefix.Trim().Length == 0 ? Expanded(DefaultPrefix) : Expanded(Prefix);

    private void Recount()
    {
        var changes = 0;
        if (Name.Trim() != _saved.Name) changes++;
        if (IsPrimary != _saved.IsPrimary) changes++;
        if (PrefixToSave != _saved.Prefix) changes++;
        if (LaunchArguments.Trim() != _saved.LaunchArguments.Trim()) changes++;
        if (RunnerChanged) changes++;
        if (ProtonVersion != _saved.ProtonVersion) changes++;

        var compatible = Versions.Entries().ToHashSet();
        changes += compatible.Count(e => !_saved.Compatible.Contains(e)) +
                   _saved.Compatible.Count(e => !compatible.Contains(e));

        HasChanges = changes > 0;
        ChangesText = changes == 1 ? "1 unsaved change" : $"{changes} unsaved changes";
        NameError = Name.Trim().Length == 0 ? "The instance needs a name." : null;
        ProtonText = ProtonChoices.FirstOrDefault(c => c.Value == ProtonVersion)?.Name
                     ?? ProtonBuilds.Describe(ProtonVersion);
        RunnerWarning = DescribeRunnerChange();
        SaveCommand.NotifyCanExecuteChanged();
    }

    private string? DescribeRunnerChange()
    {
        if (!RunnerChanged) return null;
        if (IsGameRunning) return "Close KSP before you save a runner change.";

        var runner = IsProton ? "Proton" : "Wine";
        var prefix = PrefixToSave;
        var instance = _instances.FirstOrDefault(i => i.RootPath == RootPath);
        if (instance is not null && WinePrefixes.Owns(instance, prefix, _instances))
            return $"Saving deletes the prefix in {InstanceTexts.ShortPath(prefix)}, and {runner} makes a new one " +
                   "on the next launch. Saves and mods stay. KSP's own settings (resolution, window mode) start over.";
        return $"The prefix in {InstanceTexts.ShortPath(prefix)} wasn't made by KMR or another instance uses it, " +
               $"so it isn't deleted. {runner} will use it as it is.";
    }

    private bool CanSave() => HasChanges && NameError is null && !(RunnerChanged && IsGameRunning);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        var instance = _instances.FirstOrDefault(i => i.RootPath == RootPath);
        var runnerChanged = RunnerChanged;
        if (instance is not null && Apply()) _save?.Invoke(instance, runnerChanged);
    }

    public bool Apply()
    {
        var instance = _instances.FirstOrDefault(i => i.RootPath == RootPath);
        if (instance is null || !CanSave()) return false;

        instance.Name = Name.Trim();
        if (IsPrimary)
            foreach (var other in _instances)
                other.IsPrimary = other == instance;
        else
            instance.IsPrimary = false;
        instance.PrefixPath = PrefixToSave;
        instance.LaunchArguments = LaunchArguments.Trim();
        instance.CompatibleKspVersions = Versions.Entries();
        instance.Runner = RunnerToSave;
        instance.ProtonVersion = ProtonVersion;

        _saved = new Snapshot(instance.Name, instance.IsPrimary, instance.PrefixPath, instance.LaunchArguments,
            [.. instance.CompatibleKspVersions], instance.Runner, instance.ProtonVersion);
        Name = instance.Name;
        Prefix = InstanceTexts.ShortPath(instance.PrefixPath);
        LaunchArguments = instance.LaunchArguments;
        Recount();
        return true;
    }

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Revert()
    {
        Name = _saved.Name;
        IsPrimary = _saved.IsPrimary;
        Prefix = InstanceTexts.ShortPath(_saved.Prefix);
        LaunchArguments = _saved.LaunchArguments;
        IsProton = _saved.Runner == Runner.Proton;
        ProtonVersion = _saved.ProtonVersion;
        Versions.Reset(_saved.Compatible);
    }

    private static string Expanded(string path) => path.Trim().Length == 0 ? "" : WinePrefixes.Expand(path);

    private sealed record Snapshot(
        string Name,
        bool IsPrimary,
        string Prefix,
        string LaunchArguments,
        HashSet<string> Compatible,
        Runner Runner,
        string ProtonVersion);
}