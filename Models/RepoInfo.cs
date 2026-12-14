using CommunityToolkit.Mvvm.ComponentModel;

namespace WideGit.Models;

/// <summary>Status sinkronisasi sebuah repo lokal terhadap remote-nya.</summary>
public enum RepoStatus
{
    Clean,
    Dirty,
    Behind,
    Ahead,
    Diverged,
    Detached,
    NoRemote,
    NoCommits,
    Error,
    Unknown,
}

/// <summary>Satu repository git lokal beserta status terakhirnya.</summary>
public partial class RepoInfo : ObservableObject
{
    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _path = string.Empty;

    [ObservableProperty]
    private string _remoteUrl = string.Empty;

    [ObservableProperty]
    private string _branch = string.Empty;

    [ObservableProperty]
    private string _lastCommitHash = string.Empty;

    [ObservableProperty]
    private string _lastCommitMessage = string.Empty;

    /// <summary>Tanggal commit terakhir, format "yyyy-MM-dd HH:mm".</summary>
    [ObservableProperty]
    private string _lastCommitDate = string.Empty;

    [ObservableProperty]
    private string _statusText = "Unknown";

    [ObservableProperty]
    private RepoStatus _statusKind = RepoStatus.Unknown;

    [ObservableProperty]
    private int _ahead;

    [ObservableProperty]
    private int _behind;

    [ObservableProperty]
    private bool _isDirty;

    [ObservableProperty]
    private bool _hasRemote;

    [ObservableProperty]
    private bool _hasUpstream;

    [ObservableProperty]
    private bool _hasCommits;

    [ObservableProperty]
    private bool _isUntrusted;
}
