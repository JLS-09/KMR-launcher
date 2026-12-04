using CommunityToolkit.Mvvm.ComponentModel;

namespace KMRLauncherMvvm.ViewModels.Startup;

public enum StartupStepState
{
    Pending,
    Current,
    Done,
    Skipped,
    Failed,
    Warning
}

public partial class StartupStepViewModel(string title) : ObservableObject
{
    private readonly string _defaultTitle = title;

    [ObservableProperty] private string _title = title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPending), nameof(IsCurrent), nameof(IsDone), nameof(IsSkipped),
        nameof(IsFailed), nameof(IsWarning))]
    private StartupStepState _state;

    [ObservableProperty] private string _detail = "";

    public bool IsPending => State == StartupStepState.Pending;
    public bool IsCurrent => State == StartupStepState.Current;
    public bool IsDone => State == StartupStepState.Done;
    public bool IsSkipped => State == StartupStepState.Skipped;
    public bool IsFailed => State == StartupStepState.Failed;
    public bool IsWarning => State == StartupStepState.Warning;

    public void Start(string detail = "")
    {
        Title = _defaultTitle;
        State = StartupStepState.Current;
        Detail = detail;
    }

    public void Finish(string detail, StartupStepState state = StartupStepState.Done)
    {
        State = state;
        Detail = detail;
    }

    public void Warn(string title, string detail)
    {
        Title = title;
        Finish(detail, StartupStepState.Warning);
    }
}
