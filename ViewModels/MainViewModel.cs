using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WideGit.Models;
using WideGit.Services;

namespace WideGit.ViewModels;

/// <summary>Hasil satu operasi pull pada satu repo (untuk ringkasan Update All).</summary>
internal enum PullOutcome
{
    Pulled,
    Skipped,
    Failed,
}

public partial class MainViewModel : ObservableObject
{
    private const int MaxLogLength = 60000;
    private const int TrimmedLogLength = 30000;

    private GitService _git;
    private WideGitSettings _settings;
    private CancellationTokenSource? _operationCts;
    private int _toastSequence;

    public string AppVersion { get; }

    // --- Navigasi tab di header (0 = Repositories, 1 = Logs, 2 = Settings) ---
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRepositoriesTab))]
    [NotifyPropertyChangedFor(nameof(IsLogsTab))]
    [NotifyPropertyChangedFor(nameof(IsSettingsTab))]
    private int _activeTabIndex;

    public bool IsRepositoriesTab => ActiveTabIndex == 0;

    public bool IsLogsTab => ActiveTabIndex == 1;

    public bool IsSettingsTab => ActiveTabIndex == 2;

    // --- Daftar repo ---
    [ObservableProperty] private ObservableCollection<RepoInfo> _repos = new();
    [ObservableProperty] private RepoInfo? _selectedRepo;
    [ObservableProperty] private string _scanRoot = string.Empty;
    [ObservableProperty] private string _statusSummary = "No repositories scanned yet.";

    // --- Clone ---
    [ObservableProperty] private string _cloneUrl = string.Empty;
    [ObservableProperty] private string _cloneFolderName = string.Empty;
    [ObservableProperty] private string _cloneDestination = string.Empty;
    [ObservableProperty] private bool _depth1 = true;
    [ObservableProperty] private bool _singleBranch = true;
    [ObservableProperty] private bool _isCloning;
    [ObservableProperty] private bool _isCloneProgressIndeterminate = true;
    [ObservableProperty] private double _cloneProgressValue;
    [ObservableProperty] private string _cloneProgressText = string.Empty;
    [ObservableProperty] private string _cloneProgressPercentText = string.Empty;

    // --- Settings ---
    [ObservableProperty] private string _gitExePath = "git";
    [ObservableProperty] private ObservableCollection<string> _trustedDirectories = new();

    public bool HasTrustedDirectories => TrustedDirectories.Count > 0;

    // --- Log & toast ---
    [ObservableProperty] private string _logText = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isToastVisible;
    [ObservableProperty] private string _toastMessage = string.Empty;
    [ObservableProperty] private bool _toastIsError;

    public MainViewModel(WideGitSettings? initialSettings = null)
    {
        var version = typeof(MainViewModel).Assembly.GetName().Version;
        AppVersion = version is not null
            ? $"v{version.Major}.{version.Minor}.{version.Build}"
            : "v0.1.6";

        _settings = initialSettings ?? SettingsService.Load();
        _settings.TrustedDirectories ??= new List<string>();
        _git = new GitService(_settings.GitExePath, _settings.TrustedDirectories);
        _settings.TrustedDirectories = _git.GetTrustedDirectories().ToList();
        SyncTrustedDirectoriesToUi();

        ScanRoot = _settings.ScanRoot;
        Depth1 = _settings.Depth1;
        SingleBranch = _settings.SingleBranch;
        GitExePath = _settings.GitExePath;
        CloneDestination = _settings.ScanRoot;

        AppendLog($"WideGit {AppVersion} started.");
        _ = ScanCommand.ExecuteAsync(null);
    }

    /// <summary>Nama folder clone selalu mengikuti URL yang ditempel; kosongkan jika URL dihapus.</summary>
    partial void OnCloneUrlChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            CloneFolderName = string.Empty;
            return;
        }

        var name = GitService.SuggestFolderName(value);
        if (!string.IsNullOrWhiteSpace(name))
        {
            CloneFolderName = name;
        }
    }

    [RelayCommand]
    private void SelectRepositoriesTab() => ActiveTabIndex = 0;

    [RelayCommand]
    private void SelectLogsTab() => ActiveTabIndex = 1;

    [RelayCommand]
    private void SelectSettingsTab() => ActiveTabIndex = 2;

    [RelayCommand]
    private void ClearLogs()
    {
        LogText = string.Empty;
        ShowToast("Logs cleared.");
    }

    [RelayCommand]
    private void CopyLogs()
    {
        if (string.IsNullOrWhiteSpace(LogText))
        {
            ShowToast("No logs to copy.", true);
            return;
        }

        if (!ClipboardService.TrySetText(LogText))
        {
            ShowToast("Clipboard is not available.", true);
            return;
        }

        ShowToast("Logs copied.");
    }

    /// <summary>Batalkan operasi git yang sedang berjalan (dipanggil tombol Cancel atau saat window ditutup).</summary>
    [RelayCommand]
    public void CancelOperation()
    {
        try
        {
            _operationCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Operasi sudah selesai.
        }

        // Hentikan proses git aktif secara sinkron agar tidak menjadi proses yatim saat window ditutup.
        _git.KillActiveProcesses();
    }

    // --- Log & toast ---

    /// <summary>Tambah satu baris log (dengan jam). Aman dipanggil dari thread mana pun tanpa memblokir pemanggil.</summary>
    public void AppendLog(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}";
        Dispatcher.UIThread.Post(() =>
        {
            LogText += line;
            if (LogText.Length > MaxLogLength)
            {
                var startIndex = LogText.Length - TrimmedLogLength;
                var newlineIndex = LogText.IndexOf('\n', startIndex);
                LogText = newlineIndex >= 0 && newlineIndex + 1 < LogText.Length
                    ? LogText[(newlineIndex + 1)..]
                    : LogText[startIndex..];
            }
        });
    }

    /// <summary>Tampilkan toast 4 detik; toast baru menggantikan timer toast lama tanpa race condition.</summary>
    public void ShowToast(string message, bool isError = false)
    {
        Dispatcher.UIThread.Post(() => _ = ShowToastOnUiThreadAsync(message, isError));
    }

    private async Task ShowToastOnUiThreadAsync(string message, bool isError)
    {
        ToastMessage = message;
        ToastIsError = isError;
        IsToastVisible = true;

        var sequence = ++_toastSequence;
        await Task.Delay(4000);
        if (sequence == _toastSequence)
        {
            IsToastVisible = false;
        }
    }

    // --- Scan / refresh ---

    /// <summary>Scan ulang scan root dan ganti isi Repos di UI thread (pemanggil mengatur IsBusy & CTS).</summary>
    private async Task RefreshReposCoreAsync(CancellationToken ct)
    {
        var root = ScanRoot.Trim();
        if (string.IsNullOrWhiteSpace(root))
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                Repos.Clear();
                StatusSummary = "Set a scan root folder, then press Refresh.";
            });
            return;
        }

        if (!Directory.Exists(root))
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                Repos.Clear();
                StatusSummary = "Scan root folder does not exist: " + root;
            });
            AppendLog("Scan root folder does not exist: " + root);
            return;
        }

        // Sinkronkan dan simpan ScanRoot jika pengguna mengetiknya manual di toolbar lalu menekan Refresh/Enter.
        var savedRoot = _settings.ScanRoot.Trim();
        if (!string.Equals(savedRoot, root, StringComparison.OrdinalIgnoreCase))
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (string.IsNullOrWhiteSpace(CloneDestination)
                    || string.Equals(CloneDestination.Trim(), savedRoot, StringComparison.OrdinalIgnoreCase))
                {
                    CloneDestination = root;
                }
            });

            _settings.ScanRoot = root;
            TrySaveSettingsWithNotification(_settings, "scan root");
        }

        try
        {
            AppendLog("Scanning " + root + "...");
            var repos = await _git.ScanAsync(root, warning => AppendLog(warning), ct);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                Repos.Clear();
                foreach (var repo in repos)
                {
                    Repos.Add(repo);
                }

                UpdateStatusSummary();
            });
            AppendLog($"Found {repos.Count} repositories.");
        }
        catch (OperationCanceledException)
        {
            AppendLog("Scan cancelled.");
            ShowToast("Scan cancelled.");
        }
        catch (Exception ex)
        {
            AppendLog("Scan failed: " + ex.Message);
            ShowToast("Scan failed: " + ex.Message, true);
        }
    }

    /// <summary>Hitung ringkasan status dari Repos (harus dipanggil di UI thread).</summary>
    private void UpdateStatusSummary()
    {
        var clean = Repos.Count(r => r.StatusKind == RepoStatus.Clean);
        var behind = Repos.Count(r => r.StatusKind == RepoStatus.Behind || r.StatusKind == RepoStatus.Diverged);
        var dirty = Repos.Count(r => r.StatusKind == RepoStatus.Dirty);
        var errors = Repos.Count(r => r.StatusKind == RepoStatus.Error);
        if (Repos.Count == 0)
        {
            StatusSummary = "No repositories found under " + ScanRoot.Trim();
            return;
        }

        StatusSummary = errors > 0
            ? $"{Repos.Count} repos — {clean} clean, {behind} behind, {dirty} with local changes, {errors} error"
            : $"{Repos.Count} repos — {clean} clean, {behind} behind, {dirty} with local changes";
    }

    /// <summary>Scan ulang dari disk dan fetch tiap repo (tombol Refresh di toolbar).</summary>
    [RelayCommand]
    private async Task Scan()
    {
        if (IsBusy)
        {
            return;
        }

        using var cts = BeginOperation();
        try
        {
            await RefreshReposCoreAsync(cts.Token);
        }
        finally
        {
            EndOperation(cts);
        }
    }

    // --- Clone ---

    [RelayCommand]
    private async Task CloneAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var url = CloneUrl.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            ShowToast("Paste a repository URL first.", true);
            return;
        }

        var folderName = CloneFolderName.Trim();
        if (!GitService.IsValidFolderName(folderName))
        {
            ShowToast("Folder name is invalid. Avoid path separators or special characters.", true);
            return;
        }

        var baseDestination = CloneDestination.Trim();
        if (string.IsNullOrWhiteSpace(baseDestination))
        {
            ShowToast("Pick a clone destination folder first.", true);
            return;
        }

        string fullBase;
        string dest;
        try
        {
            fullBase = Path.GetFullPath(baseDestination);
            dest = Path.GetFullPath(Path.Combine(fullBase, folderName));
        }
        catch (Exception ex)
        {
            ShowToast("Destination path is invalid: " + ex.Message, true);
            return;
        }

        var normalizedBase = fullBase.EndsWith(Path.DirectorySeparatorChar)
            ? fullBase
            : fullBase + Path.DirectorySeparatorChar;
        if (!dest.StartsWith(normalizedBase, StringComparison.OrdinalIgnoreCase))
        {
            ShowToast("Destination path escapes the selected folder.", true);
            return;
        }

        if (Directory.Exists(dest))
        {
            ShowToast("Destination already exists: " + dest, true);
            return;
        }

        using var cts = BeginOperation();
        IsCloning = true;
        IsCloneProgressIndeterminate = true;
        CloneProgressValue = 0;
        CloneProgressText = $"Connecting to {url}...";
        CloneProgressPercentText = string.Empty;
        try
        {
            AppendLog($"Cloning {url} to {dest}...");
            var streamedLines = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
            var result = await _git.CloneAsync(
                url,
                dest,
                Depth1,
                SingleBranch,
                line =>
                {
                    var trimmedLine = line.Trim();
                    if (!string.IsNullOrEmpty(trimmedLine))
                    {
                        streamedLines.TryAdd(trimmedLine, 0);
                    }

                    AppendLog(line);
                },
                progress => Dispatcher.UIThread.Post(() =>
                {
                    if (progress.Percent is { } pct)
                    {
                        IsCloneProgressIndeterminate = false;
                        CloneProgressValue = pct;
                        CloneProgressPercentText = $"{pct}%";
                    }
                    else
                    {
                        IsCloneProgressIndeterminate = true;
                        CloneProgressPercentText = string.Empty;
                    }

                    CloneProgressText = string.IsNullOrWhiteSpace(progress.Detail)
                        ? progress.Stage
                        : $"{progress.Stage} — {progress.Detail}";
                }),
                cts.Token);

            if (result.Success)
            {
                AppendLog("Clone done: " + dest);
                ShowToast($"Cloned {folderName}.");
                CloneUrl = string.Empty;
                CloneFolderName = string.Empty;
                IsCloneProgressIndeterminate = true;
                CloneProgressText = "Scanning repositories...";
                CloneProgressPercentText = string.Empty;
                await RefreshReposCoreAsync(cts.Token);
            }
            else if (cts.Token.IsCancellationRequested)
            {
                AppendLog("Clone cancelled.");
                if (Directory.Exists(dest))
                {
                    if (TryDeletePartialCloneDirectory(dest, out var cleanupError))
                    {
                        AppendLog("Cleaned up partial clone folder: " + dest);
                    }
                    else
                    {
                        AppendLog($"Could not remove partial clone folder '{dest}': {cleanupError}");
                    }
                }

                ShowToast("Clone cancelled.");
            }
            else
            {
                // Hanya tulis baris error yang belum sempat di-stream (mis. timeout atau git.exe tidak ditemukan)
                // agar pesan error dari stderr tidak muncul dua kali di Logs.
                if (!string.IsNullOrWhiteSpace(result.Error))
                {
                    foreach (var errLine in result.Error.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
                    {
                        var trimmedErr = errLine.Trim();
                        if (!string.IsNullOrEmpty(trimmedErr) && !streamedLines.ContainsKey(trimmedErr))
                        {
                            AppendLog(trimmedErr);
                        }
                    }
                }

                ShowToast("Clone failed. See the log for details.", true);
            }
        }
        finally
        {
            IsCloning = false;
            IsCloneProgressIndeterminate = false;
            CloneProgressValue = 0;
            CloneProgressText = string.Empty;
            CloneProgressPercentText = string.Empty;
            EndOperation(cts);
        }
    }

    /// <summary>Hapus folder sisa clone yang dibatalkan, termasuk file .git yang ber-atribut ReadOnly.</summary>
    private static bool TryDeletePartialCloneDirectory(string path, out string? error)
    {
        try
        {
            var dirInfo = new DirectoryInfo(path);
            if (!dirInfo.Exists)
            {
                error = null;
                return true;
            }

            foreach (var entry in dirInfo.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
            {
                if ((entry.Attributes & FileAttributes.ReadOnly) != 0)
                {
                    entry.Attributes &= ~FileAttributes.ReadOnly;
                }
            }

            dirInfo.Delete(recursive: true);
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    // --- Pull ---

    /// <summary>Pull satu repo (tanpa guard IsBusy; pemanggil yang mengatur IsBusy & CTS).</summary>
    private async Task<PullOutcome> PullRepoAsync(RepoInfo repo, bool quiet, CancellationToken ct)
    {
        if (repo.StatusKind == RepoStatus.Error)
        {
            AppendLog($"Skipped {repo.Name}: {repo.StatusText}.");
            if (!quiet)
            {
                ShowToast($"Skipped {repo.Name}: {repo.StatusText}.", true);
            }

            return PullOutcome.Skipped;
        }

        if (repo.IsDirty)
        {
            AppendLog($"Skipped {repo.Name}: repo has local changes.");
            if (!quiet)
            {
                ShowToast($"Skipped {repo.Name}: repo has local changes.", true);
            }

            return PullOutcome.Skipped;
        }

        if (!repo.HasCommits)
        {
            AppendLog($"Skipped {repo.Name}: repo has no commits yet.");
            if (!quiet)
            {
                ShowToast($"Skipped {repo.Name}: repo has no commits yet.", true);
            }

            return PullOutcome.Skipped;
        }

        if (!repo.HasRemote)
        {
            AppendLog($"Skipped {repo.Name}: repo has no remote.");
            if (!quiet)
            {
                ShowToast($"Skipped {repo.Name}: repo has no remote.", true);
            }

            return PullOutcome.Skipped;
        }

        if (repo.StatusKind == RepoStatus.Detached)
        {
            AppendLog($"Skipped {repo.Name}: repository is in detached HEAD state.");
            if (!quiet)
            {
                ShowToast($"Skipped {repo.Name}: repository is in detached HEAD state.", true);
            }

            return PullOutcome.Skipped;
        }

        if (!repo.HasUpstream)
        {
            AppendLog($"Skipped {repo.Name}: branch has no upstream.");
            if (!quiet)
            {
                ShowToast($"Skipped {repo.Name}: branch has no upstream.", true);
            }

            return PullOutcome.Skipped;
        }

        if (repo.StatusKind == RepoStatus.Diverged)
        {
            AppendLog($"Skipped {repo.Name}: branch has diverged from upstream.");
            if (!quiet)
            {
                ShowToast($"Skipped {repo.Name}: branch has diverged from upstream.", true);
            }

            return PullOutcome.Skipped;
        }

        if (quiet && repo.Behind == 0)
        {
            AppendLog($"Skipped {repo.Name}: already up to date.");
            return PullOutcome.Skipped;
        }

        AppendLog($"Pulling {repo.Name}...");
        var result = await _git.PullAsync(repo, ct);
        if (!string.IsNullOrWhiteSpace(result.Output))
        {
            AppendLog(result.Output.Trim());
        }

        if (!result.Success && !string.IsNullOrWhiteSpace(result.Error))
        {
            AppendLog(result.Error.Trim());
        }

        if (!result.Success)
        {
            if (!quiet)
            {
                ShowToast(
                    ct.IsCancellationRequested
                        ? $"Pull cancelled for {repo.Name}."
                        : $"Pull failed for {repo.Name}. See the log.",
                    !ct.IsCancellationRequested);
            }

            return PullOutcome.Failed;
        }

        // git pull sudah melakukan fetch; baca status lokal tanpa fetch kedua kali.
        var snapshot = await _git.FetchSnapshotAsync(repo.Path, fetch: false, ct: ct);
        await Dispatcher.UIThread.InvokeAsync(() => GitService.ApplySnapshot(repo, snapshot));
        AppendLog($"Pulled {repo.Name}.");
        if (!quiet)
        {
            ShowToast($"Pulled {repo.Name}.");
        }

        return PullOutcome.Pulled;
    }

    [RelayCommand]
    private async Task PullAsync(RepoInfo? repo)
    {
        if (IsBusy)
        {
            return;
        }

        repo ??= SelectedRepo;
        if (repo is null)
        {
            ShowToast("Select a repository first.", true);
            return;
        }

        using var cts = BeginOperation();
        try
        {
            await PullRepoAsync(repo, quiet: false, cts.Token);
            UpdateStatusSummary();
        }
        catch (OperationCanceledException)
        {
            AppendLog($"Pull cancelled for {repo.Name}.");
            ShowToast($"Pull cancelled for {repo.Name}.");
        }
        finally
        {
            EndOperation(cts);
        }
    }

    [RelayCommand]
    private async Task UpdateAllAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ScanRoot))
        {
            ShowToast("Set a scan root folder first.", true);
            return;
        }

        using var cts = BeginOperation();
        try
        {
            // Fetch status remote terbaru dulu agar informasi Behind tidak basi.
            await RefreshReposCoreAsync(cts.Token);
            if (cts.Token.IsCancellationRequested)
            {
                return;
            }

            if (Repos.Count == 0)
            {
                ShowToast("No repositories to update.", true);
                return;
            }

            var pulled = 0;
            var skipped = 0;
            var failed = 0;
            foreach (var repo in Repos.ToList())
            {
                if (cts.Token.IsCancellationRequested)
                {
                    break;
                }

                var outcome = await PullRepoAsync(repo, quiet: true, cts.Token);
                switch (outcome)
                {
                    case PullOutcome.Pulled: pulled++; break;
                    case PullOutcome.Skipped: skipped++; break;
                    case PullOutcome.Failed: failed++; break;
                }
            }

            UpdateStatusSummary();
            if (cts.Token.IsCancellationRequested)
            {
                AppendLog($"Update all cancelled: {pulled} pulled, {skipped} skipped, {failed} failed.");
                ShowToast($"Update all cancelled ({pulled} pulled).");
            }
            else
            {
                AppendLog($"Update all done: {pulled} pulled, {skipped} skipped, {failed} failed.");
                ShowToast($"Update all done: {pulled} pulled, {skipped} skipped, {failed} failed.", failed > 0);
            }
        }
        catch (OperationCanceledException)
        {
            UpdateStatusSummary();
            AppendLog("Update all cancelled.");
            ShowToast("Update all cancelled.");
        }
        finally
        {
            EndOperation(cts);
        }
    }

    // --- Buka folder / salin URL ---

    [RelayCommand]
    private void OpenFolder(RepoInfo? repo)
    {
        repo ??= SelectedRepo;
        if (repo is null)
        {
            ShowToast("Select a repository first.", true);
            return;
        }

        if (!Directory.Exists(repo.Path))
        {
            ShowToast("Folder not found: " + repo.Path, true);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = repo.Path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast("Could not open folder: " + ex.Message, true);
        }
    }

    [RelayCommand]
    private void CopyRemoteUrl(RepoInfo? repo)
    {
        repo ??= SelectedRepo;
        if (repo is null || string.IsNullOrWhiteSpace(repo.RemoteUrl))
        {
            ShowToast("This repository has no remote URL to copy.", true);
            return;
        }

        if (!ClipboardService.TrySetText(repo.RemoteUrl))
        {
            ShowToast("Clipboard is not available.", true);
            return;
        }

        ShowToast("Remote URL copied.");
    }

    // --- Folder picker & settings ---

    private Window? GetMainWindow() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null;

    [RelayCommand]
    private async Task BrowseScanRootAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var window = GetMainWindow();
        if (window is null)
        {
            ShowToast("Main window is not available.", true);
            return;
        }

        var picked = FolderPicker.PickFolder(window, ScanRoot);
        if (picked is not null)
        {
            var previousRoot = ScanRoot.Trim();
            ScanRoot = picked;
            if (string.IsNullOrWhiteSpace(CloneDestination)
                || string.Equals(CloneDestination.Trim(), previousRoot, StringComparison.OrdinalIgnoreCase))
            {
                CloneDestination = picked;
            }

            _settings.ScanRoot = picked;
            TrySaveSettingsWithNotification(_settings, "scan root");

            AppendLog("Scan root picked: " + picked);
            await Scan();
        }
    }

    [RelayCommand]
    private async Task TrustRepoAsync(RepoInfo? repo)
    {
        if (IsBusy)
        {
            return;
        }

        repo ??= SelectedRepo;
        if (repo is null)
        {
            ShowToast("Select a repository first.", true);
            return;
        }

        var normalized = GitService.NormalizeSafeDirectoryPath(repo.Path);
        if (string.IsNullOrEmpty(normalized))
        {
            ShowToast("Repository path is invalid.", true);
            return;
        }

        _git.AddTrustedDirectory(normalized);
        _settings.TrustedDirectories = _git.GetTrustedDirectories().ToList();
        SyncTrustedDirectoriesToUi();

        var saved = TrySaveSettingsWithNotification(_settings, "trusted repository");
        AppendLog($"Trusted repository in WideGit: {normalized}");

        using var cts = BeginOperation();
        try
        {
            var snapshot = await _git.FetchSnapshotAsync(repo.Path, fetch: true, warning => AppendLog(warning), cts.Token);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                GitService.ApplySnapshot(repo, snapshot);
                UpdateStatusSummary();
            });

            if (saved)
            {
                ShowToast($"Trusted {repo.Name}.");
            }
        }
        catch (OperationCanceledException)
        {
            AppendLog($"Refresh cancelled for {repo.Name}.");
            ShowToast($"Refresh cancelled for {repo.Name}.");
        }
        finally
        {
            EndOperation(cts);
        }
    }

    [RelayCommand]
    private async Task RemoveTrustedDirectoryAsync(string? directory)
    {
        if (IsBusy || string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        if (!_git.RemoveTrustedDirectory(directory))
        {
            return;
        }

        _settings.TrustedDirectories = _git.GetTrustedDirectories().ToList();
        SyncTrustedDirectoriesToUi();

        var saved = TrySaveSettingsWithNotification(_settings, "trusted repository removal");
        AppendLog($"Removed trusted repository: {directory}");

        var matchingRepo = Repos.FirstOrDefault(r =>
            string.Equals(GitService.NormalizeSafeDirectoryPath(r.Path), directory, StringComparison.OrdinalIgnoreCase));
        if (matchingRepo is not null)
        {
            using var cts = BeginOperation();
            try
            {
                var snapshot = await _git.FetchSnapshotAsync(matchingRepo.Path, fetch: false, warning => AppendLog(warning), cts.Token);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    GitService.ApplySnapshot(matchingRepo, snapshot);
                    UpdateStatusSummary();
                });
            }
            catch (OperationCanceledException)
            {
                // Abaikan jika refresh status dibatalkan.
            }
            finally
            {
                EndOperation(cts);
            }
        }

        if (saved)
        {
            ShowToast("Trusted repository removed.");
        }
    }

    [RelayCommand]
    private void BrowseCloneDestination()
    {
        if (IsBusy)
        {
            return;
        }

        var window = GetMainWindow();
        if (window is null)
        {
            ShowToast("Main window is not available.", true);
            return;
        }

        var picked = FolderPicker.PickFolder(window, CloneDestination);
        if (picked is not null)
        {
            CloneDestination = picked;
            AppendLog("Clone destination picked: " + picked);
        }
    }

    [RelayCommand]
    private void SaveSettings()
    {
        var previousRoot = _settings.ScanRoot.Trim();
        var updated = new WideGitSettings
        {
            ScanRoot = ScanRoot.Trim(),
            Depth1 = Depth1,
            SingleBranch = SingleBranch,
            GitExePath = string.IsNullOrWhiteSpace(GitExePath) ? "git" : GitExePath.Trim(),
            TrustedDirectories = _git.GetTrustedDirectories().ToList(),
            WindowWidth = _settings.WindowWidth,
            WindowHeight = _settings.WindowHeight,
            WindowX = _settings.WindowX,
            WindowY = _settings.WindowY,
            WindowMaximized = _settings.WindowMaximized,
        };

        if (!TrySaveSettingsWithNotification(updated, "settings"))
        {
            return;
        }

        _settings = updated;
        _git = new GitService(_settings.GitExePath, _settings.TrustedDirectories);
        SyncTrustedDirectoriesToUi();
        ScanRoot = _settings.ScanRoot;
        if (string.IsNullOrWhiteSpace(CloneDestination)
            || string.Equals(CloneDestination.Trim(), previousRoot, StringComparison.OrdinalIgnoreCase))
        {
            CloneDestination = _settings.ScanRoot;
        }

        GitExePath = _settings.GitExePath;
        AppendLog("Settings saved to settings.json (next to the exe).");
        ShowToast("Settings saved.");
    }

    private void SyncTrustedDirectoriesToUi()
    {
        TrustedDirectories.Clear();
        foreach (var dir in _git.GetTrustedDirectories())
        {
            TrustedDirectories.Add(dir);
        }

        OnPropertyChanged(nameof(HasTrustedDirectories));
    }

    private bool TrySaveSettingsWithNotification(WideGitSettings settings, string context)
    {
        if (SettingsService.TrySave(settings, out var error))
        {
            return true;
        }

        var message = $"Failed to save {context}: {error}";
        AppendLog(message);
        ShowToast(message, true);
        return false;
    }

    /// <summary>Simpan ukuran, posisi, dan status maximize jendela ke settings.json.</summary>
    public void SaveWindowState(double width, double height, int? x, int? y, bool isMaximized)
    {
        _settings.WindowWidth = width;
        _settings.WindowHeight = height;
        _settings.WindowX = x;
        _settings.WindowY = y;
        _settings.WindowMaximized = isMaximized;
        _ = SettingsService.TrySave(_settings, out _);
    }

    private CancellationTokenSource BeginOperation()
    {
        var cts = new CancellationTokenSource();
        _operationCts = cts;
        IsBusy = true;
        return cts;
    }

    private void EndOperation(CancellationTokenSource cts)
    {
        if (ReferenceEquals(_operationCts, cts))
        {
            _operationCts = null;
        }

        IsBusy = false;
    }
}
