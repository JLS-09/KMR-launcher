using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using KMRLauncherMvvm.Controls;
using KMRLauncherMvvm.Models;

namespace KMRLauncherMvvm.ViewModels.Discover;

public partial class ModListItemViewModel : ObservableObject
{
    public Mod Mod { get; }
    public string Authors { get; }
    public DateTime? LastUpdated { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Downloads))]
    private long? _downloadCount;

    public string Downloads => DiscoverFilter.FormatDownloads(DownloadCount);

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private ModVersion _selectedVersion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    [NotifyPropertyChangedFor(nameof(StatusKind))]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private ModFit _fit = ModFit.None;

    public bool HasStatus => Fit.Kind is not null;
    public ModStatusKind StatusKind => Fit.Kind ?? ModStatusKind.Fits;
    public string StatusText => Fit.Text;

    private bool _versionPicked;

    public event Action<ModListItemViewModel>? SelectionChanged;

    public ModListItemViewModel(Mod mod)
    {
        Mod = mod;
        Authors = DiscoverFilter.ShortAuthors(mod.Author);
        LastUpdated = mod.Versions.Max(v => v.ReleaseDate?.ToUniversalTime());
        _selectedVersion = mod.Versions[0];
    }

    public void SelectVersion(ModVersion version)
    {
        _versionPicked = true;
        SelectedVersion = version;
        IsSelected = true;
    }

    public void CopySelection(ModListItemViewModel old)
    {
        var picked = old._versionPicked
            ? Mod.Versions.FirstOrDefault(v => v.Version == old.SelectedVersion.Version)
            : null;
        if (picked is not null) SelectVersion(picked);
        else IsSelected = true;
    }

    partial void OnIsSelectedChanged(bool value)
    {
        if (value && !_versionPicked) SelectedVersion = Fit.NewestFit ?? Mod.Versions[0];
        if (!value) _versionPicked = false;
        SelectionChanged?.Invoke(this);
    }

    partial void OnFitChanged(ModFit value)
    {
        if (!IsSelected) SelectedVersion = value.NewestFit ?? Mod.Versions[0];
    }
}