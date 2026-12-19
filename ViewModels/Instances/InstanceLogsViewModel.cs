using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KMRLauncherMvvm.Data;
using KMRLauncherMvvm.Models;
using KMRLauncherMvvm.Services;

namespace KMRLauncherMvvm.ViewModels.Instances;

public enum LogLevelFilter
{
    All,
    Warnings,
    Errors
}

public sealed record LogFooter(string Text);

public partial class SessionRowViewModel(LogSession session) : ObservableObject
{
    public LogSession Session { get; } = session;
    public string When { get; } = InstanceTexts.DayAndTime(session.Started);
    public string RunnerText { get; } = session.Runner == Runner.Proton ? "Proton" : "Wine";
    public string? Error { get; } = session.Status == SessionStatus.DidntStart ? session.Error : null;
    public bool HasError => !string.IsNullOrEmpty(Error);

    public string StatusText => Session.Status switch
    {
        SessionStatus.Running => "Running",
        SessionStatus.DidntStart => "Didn't start",
        SessionStatus.Crashed => "Crashed",
        SessionStatus.Stopped => "Stopped",
        _ => "Exited"
    };

    public bool IsRunning => Session.Status == SessionStatus.Running;
    public bool IsCrashed => Session.Status == SessionStatus.Crashed;
    public bool IsDidntStart => Session.Status == SessionStatus.DidntStart;

    [ObservableProperty] private string _durationText = LogTexts.Duration(session.Duration);

    public void Tick() => DurationText = LogTexts.Duration(Session.Duration);
}

public sealed partial class ModErrorChip(string mod, int count) : ObservableObject
{
    public string Mod { get; } = mod;
    public string Name => Mod == "" ? "No mod named" : Mod;
    public int Count { get; set; } = count;
    public string CountText => Count.ToString("N0", CultureInfo.InvariantCulture);
    [ObservableProperty] private bool _isSelected;
}

public static class LogTexts
{
    public static string Duration(TimeSpan duration)
    {
        var minutes = (int)Math.Max(0, duration.TotalMinutes);
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60}h {minutes % 60:00}m";
    }

    public static string Crashed(TimeSpan duration) => $"KSP crashed after {Duration(duration)}";

    public static string Missing(LogFile file, bool running) => (file, running) switch
    {
        (LogFile.Launch, _) => "Nothing was written for this launch.",
        (_, true) => $"KSP hasn't written {LogStore.FileName(file)} for this launch yet.",
        _ => $"There's no {LogStore.FileName(file)} for this launch."
    };
}

public partial class InstanceLogsViewModel : ObservableObject
{
    private readonly LogStore _logs;
    private readonly InstanceService _instances;
    private readonly ModListService _modList;
    private readonly NavigationService _navigation;
    private readonly DispatcherTimer _timer;

    private Instance? _instance;
    private LogDocument? _document;
    private ModIndex _mods = ModIndex.Empty;
    private int _loadVersion;
    private int? _pendingJump;
    private readonly Dictionary<string, ModErrorChip> _chipsByMod = [];
    private int _warningCount;
    private int _errorCount;

    [ObservableProperty] private IReadOnlyList<SessionRowViewModel> _sessions = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCrash), nameof(ShowDidntStart), nameof(CrashTitle), nameof(CrashText),
        nameof(CanJump))]
    private SessionRowViewModel? _selectedSession;

    [ObservableProperty] private LogFile _file = LogFile.Ksp;
    [ObservableProperty] private string _pathText = "";
    [ObservableProperty] private string _filterText = "";
    [ObservableProperty] private LogLevelFilter _level = LogLevelFilter.All;
    [ObservableProperty] private string _warningsCountText = "";
    [ObservableProperty] private string _errorsCountText = "";
    [ObservableProperty] private IReadOnlyList<ModErrorChip> _errorsByMod = [];
    [ObservableProperty] private string? _emptyText;
    [ObservableProperty] private string _wineDebugText = "";
    [ObservableProperty] private string? _actionError;

    public ObservableCollection<object> Items { get; private set; } = [];

    public bool HasSessions => Sessions.Count > 0;
    public string SessionsCountText => Sessions.Count.ToString(CultureInfo.InvariantCulture);
    public bool ShowErrorsByMod => ErrorsByMod.Count > 0;
    public bool ShowCrash => SelectedSession?.IsCrashed == true;
    public bool ShowDidntStart => SelectedSession?.IsDidntStart == true;
    public string CrashTitle => SelectedSession is { } row ? LogTexts.Crashed(row.Session.Duration) : "";

    public string CrashText => SelectedSession?.Session switch
    {
        { Status: SessionStatus.Crashed } s => s.CrashText ?? "",
        { Status: SessionStatus.DidntStart } s => s.Error ?? "KSP exited before it started.",
        _ => ""
    };

    public bool CanJump => SelectedSession?.Session is { Status: SessionStatus.Crashed, CrashLine: not null };

    public event Action<object>? ScrollRequested;

    public bool IsActive
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (value)
            {
                Refresh();
                _timer.Start();
            }
            else _timer.Stop();
        }
    }

    public InstanceLogsViewModel(LogStore logs, InstanceService instances, ModListService modList,
        NavigationService navigation)
    {
        _logs = logs;
        _instances = instances;
        _modList = modList;
        _navigation = navigation;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        logs.Changed += instance => Dispatcher.UIThread.Post(() =>
        {
            if (IsActive && instance.RootPath == _instance?.RootPath) Refresh();
        });
        instances.Changed += () => Dispatcher.UIThread.Post(ShowWineDebug);
        ShowWineDebug();
    }

    private void ShowWineDebug() =>
        WineDebugText = SettingsPageViewModel.DescribeWineDebug(_instances.Settings.WineDebug);

    public void Show(Instance instance)
    {
        if (_instance?.RootPath != instance.RootPath)
        {
            _instance = instance;
            Sessions = [];
            SelectedSession = null;
        }

        _instance = instance;
        if (IsActive) Refresh();
    }

    public void SelectNewest()
    {
        Refresh();
        SelectedSession = Sessions.FirstOrDefault();
    }

    private void Refresh()
    {
        if (_instance is not { } instance) return;

        var previous = SelectedSession?.Session;
        var wasNewest = SelectedSession is null || SelectedSession == Sessions.FirstOrDefault();
        var rows = _logs.List(instance).Select(s => new SessionRowViewModel(s)).ToList();
        Sessions = rows;

        var same = previous is null ? null : rows.FirstOrDefault(r => r.Session.Folder == previous.Folder);
        var next = wasNewest ? rows.FirstOrDefault() : same ?? rows.FirstOrDefault();
        if (next is null)
        {
            SelectedSession = null;
            ClearDocument();
            return;
        }

        _keepDocument = next.Session.Folder == previous?.Folder && next.Session.Status == previous.Status;
        SelectedSession = next;
        _keepDocument = false;
    }

    private bool _keepDocument;

    partial void OnSessionsChanged(IReadOnlyList<SessionRowViewModel> value)
    {
        OnPropertyChanged(nameof(HasSessions));
        OnPropertyChanged(nameof(SessionsCountText));
    }

    partial void OnSelectedSessionChanged(SessionRowViewModel? oldValue, SessionRowViewModel? newValue)
    {
        if (_keepDocument || newValue is null) return;

        var sameSession = oldValue?.Session.Folder == newValue.Session.Folder;
        if (!sameSession)
        {
            FilterText = "";
            Level = LogLevelFilter.All;
            File = newValue.IsDidntStart ? LogFile.Launch : LogFile.Ksp;
        }

        _ = LoadAsync();
    }

    partial void OnFileChanged(LogFile value) => _ = LoadAsync();
    partial void OnFilterTextChanged(string value) => Rebuild();
    partial void OnLevelChanged(LogLevelFilter value) => Rebuild();

    partial void OnErrorsByModChanged(IReadOnlyList<ModErrorChip> value) => OnPropertyChanged(nameof(ShowErrorsByMod));

    private string? SelectedMod => ErrorsByMod.FirstOrDefault(c => c.IsSelected)?.Mod;

    private void ClearDocument()
    {
        _document = null;
        PathText = "";
        EmptyText = null;
        ErrorsByMod = [];
        _chipsByMod.Clear();
        _warningCount = _errorCount = 0;
        UpdateCounts();
        Items = [];
        OnPropertyChanged(nameof(Items));
    }

    private async Task LoadAsync()
    {
        if (_instance is not { } instance || SelectedSession is not { } row) return;

        var version = ++_loadVersion;
        var live = row.IsRunning;
        var file = File;
        var path = LogStore.Source(instance, row.Session, file, live);
        _mods = ModIndex.For(instance, NameOf);

        var document = path is null
            ? null
            : await Task.Run(() =>
            {
                var d = new LogDocument(path, file, _mods);
                d.ReadMore(final: !live);
                return d;
            });
        if (version != _loadVersion) return;

        _document = document;
        _chipsByMod.Clear();
        _warningCount = _errorCount = 0;
        if (document is not null) Count(document.Lines);
        ShowChips();
        UpdatePath();
        Rebuild();

        if (_pendingJump is { } jump)
        {
            _pendingJump = null;
            if (document?.Lines.FirstOrDefault(l => l.Number == jump) is { } target) ScrollRequested?.Invoke(target);
        }
    }

    private string? NameOf(string identifier) =>
        _modList.Mods?.FirstOrDefault(m => m.Id == identifier)?.Name;

    private void UpdatePath()
    {
        if (_document is null || _instance is null)
        {
            PathText = "";
            return;
        }

        var root = _instance.RootPath;
        var path = _document.Path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? Path.GetRelativePath(root, _document.Path)
            : InstanceTexts.ShortPath(_document.Path);
        PathText = $"{path} · {InstalledMods.FormatSize(_document.Length)}";
    }

    private void Count(IEnumerable<LogLine> lines)
    {
        foreach (var line in lines.Where(l => !l.IsContinuation))
        {
            if (line.Level >= LogLevel.Warning) _warningCount++;
            if (line.Level != LogLevel.Error) continue;

            _errorCount++;
            var mod = line.Mod ?? "";
            if (_chipsByMod.TryGetValue(mod, out var chip)) chip.Count++;
            else _chipsByMod[mod] = new ModErrorChip(mod, 1);
        }

        UpdateCounts();
    }

    private void UpdateCounts()
    {
        WarningsCountText = _warningCount.ToString("N0", CultureInfo.InvariantCulture);
        ErrorsCountText = _errorCount.ToString("N0", CultureInfo.InvariantCulture);
    }

    private void ShowChips()
    {
        var selected = SelectedMod;
        var chips = _chipsByMod.Values
            .OrderBy(c => c.Mod == "")
            .ThenByDescending(c => c.Count)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(c => new ModErrorChip(c.Mod, c.Count) { IsSelected = c.Mod == selected })
            .ToList();
        ErrorsByMod = chips;
    }

    private bool Matches(LogLine line, string? mod)
    {
        switch (Level)
        {
            case LogLevelFilter.Warnings when line.Level < LogLevel.Warning:
            case LogLevelFilter.Errors when line.Level < LogLevel.Error:
                return false;
        }

        if (mod is not null && (line.Level != LogLevel.Error || (line.Mod ?? "") != mod)) return false;
        return FilterText.Length == 0 || line.Raw.Contains(FilterText, StringComparison.OrdinalIgnoreCase);
    }

    private void Rebuild()
    {
        if (_document is null)
        {
            EmptyText = SelectedSession is { } row ? LogTexts.Missing(File, row.IsRunning) : null;
            Items = [];
            OnPropertyChanged(nameof(Items));
            return;
        }

        var mod = SelectedMod;
        var shown = _document.Lines.Where(l => Matches(l, mod)).Cast<object>().ToList();
        EmptyText = _document.Lines.Count == 0 ? LogTexts.Missing(File, SelectedSession?.IsRunning == true) : null;
        shown.Add(Footer(shown.Count));
        Items = new ObservableCollection<object>(shown);
        OnPropertyChanged(nameof(Items));
    }

    private LogFooter Footer(int shown) =>
        new($"Showing {shown.ToString("N0", CultureInfo.InvariantCulture)} of " +
            $"{(_document?.Lines.Count ?? 0).ToString("N0", CultureInfo.InvariantCulture)} lines");

    private void Tick()
    {
        foreach (var running in Sessions.Where(r => r.IsRunning)) running.Tick();
        if (_instance is not { } instance || SelectedSession is not { IsRunning: true } row) return;

        if (_document is null)
        {
            if (LogStore.Source(instance, row.Session, File, live: true) is not null) _ = LoadAsync();
            return;
        }

        var added = _document.ReadMore(final: false);
        if (_document.WasReset)
        {
            _ = LoadAsync();
            return;
        }

        UpdatePath();
        if (added.Count == 0) return;

        Count(added);
        if (_chipsByMod.Count != ErrorsByMod.Count || added.Any(l => l.IsError)) ShowChips();

        var mod = SelectedMod;
        var footerIndex = Items.Count - 1;
        foreach (var line in added.Where(l => Matches(l, mod))) Items.Insert(footerIndex++, line);
        Items[^1] = Footer(Items.Count - 1);
        EmptyText = null;
    }

    [RelayCommand]
    private void ShowFile(LogFile file) => File = file;

    [RelayCommand]
    private void SetLevel(LogLevelFilter level) => Level = level;

    [RelayCommand]
    private void ToggleMod(ModErrorChip chip)
    {
        var select = !chip.IsSelected;
        foreach (var c in ErrorsByMod) c.IsSelected = false;
        chip.IsSelected = select;
        Rebuild();
    }

    [RelayCommand]
    private void JumpToCrash()
    {
        if (SelectedSession?.Session is not { CrashLine: { } line, CrashFile: { } file }) return;

        foreach (var chip in ErrorsByMod) chip.IsSelected = false;
        FilterText = "";
        Level = LogLevelFilter.All;
        if (File != file)
        {
            _pendingJump = line;
            File = file;
            return;
        }

        Rebuild();
        if (_document?.Lines.FirstOrDefault(l => l.Number == line) is { } target) ScrollRequested?.Invoke(target);
    }

    public string ShownText() =>
        string.Join('\n', Items.OfType<LogLine>().Select(l => l.Raw));

    [RelayCommand]
    private void OpenFolder()
    {
        if (SelectedSession is not { } row) return;

        ActionError = null;
        try
        {
            Helpers.Open(row.Session.Folder);
        }
        catch (Exception e)
        {
            ActionError = $"Couldn't open the folder: {e.Message}";
        }
    }

    [RelayCommand]
    private void ChangeWineDebug() => _navigation.NavigateTo(ApplicationPageNames.Settings, SettingsSection.Launching);
}
