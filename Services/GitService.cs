using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using WideGit.Models;

namespace WideGit.Services;

/// <summary>
/// Semua akses ke git lewat CLI (git.exe), tanpa library tambahan.
/// Setiap method mengembalikan hasil, tidak pernah throw untuk exit code != 0.
/// </summary>
public sealed partial class GitService
{
    private const int MaxParallelRefreshes = 4;
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();
    private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly object _activeProcessesLock = new();
    private readonly HashSet<Process> _activeProcesses = new();
    private readonly object _trustedDirectoriesLock = new();
    private readonly HashSet<string> _trustedDirectories = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Hasil satu pemanggilan git CLI.</summary>
    public record GitResult(bool Success, int ExitCode, string Output, string Error);

    /// <summary>Progres real-time dari output "git clone --progress".</summary>
    public sealed record CloneProgress(string Stage, int? Percent, string Detail, bool IsDone);

    /// <summary>Snapshot status satu repo yang dikumpulkan di background thread.</summary>
    public sealed record RepoSnapshot(
        string Branch,
        string RemoteUrl,
        bool HasRemote,
        bool HasUpstream,
        bool HasCommits,
        string LastCommitHash,
        string LastCommitMessage,
        string LastCommitDate,
        int Ahead,
        int Behind,
        bool IsDirty,
        RepoStatus StatusKind,
        string StatusText,
        bool IsUntrusted = false);

    /// <summary>Hasil parsing output "git status --porcelain=v2 --branch".</summary>
    public readonly record struct PorcelainStatus(
        string Branch,
        bool HasCommits,
        bool HasUpstream,
        int Ahead,
        int Behind,
        int DirtyCount);

    private static readonly string[] BundledGitCandidates =
    [
        Path.Combine("PortableGit", "cmd", "git.exe"),
        Path.Combine("PortableGit", "bin", "git.exe"),
        Path.Combine("git", "cmd", "git.exe"),
        Path.Combine("git", "bin", "git.exe"),
        "git.exe",
    ];

    private readonly string _gitExePath;

    /// <summary>Path final executable git yang dipakai (mendukung auto-detect PortableGit di samping exe).</summary>
    public string ResolvedGitExePath => _gitExePath;

    /// <summary>Buat service baru; gitExePath boleh "git" (auto-detect PortableGit lokal dulu lalu PATH), path relatif, atau path absolut ke git.exe.</summary>
    public GitService(string gitExePath, IEnumerable<string>? trustedDirectories = null)
    {
        _gitExePath = ResolveGitExecutable(gitExePath);
        SetTrustedDirectories(trustedDirectories);
    }

    /// <summary>
    /// Tentukan lokasi git.exe secara portabel:
    /// - Jika kosong / "git" / "git.exe": cari PortableGit/git di samping exe terlebih dahulu, fallback ke "git" (PATH).
    /// - Jika path relatif (mis. "PortableGit\cmd\git.exe"): cocokkan relatif terhadap folder exe bila ada.
    /// </summary>
    public static string ResolveGitExecutable(string? configuredPath, string? baseDirectory = null)
    {
        var appDir = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory
            : baseDirectory;
        var trimmed = configuredPath?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(trimmed)
            || string.Equals(trimmed, "git", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "git.exe", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var candidate in BundledGitCandidates)
            {
                var fullCandidate = Path.Combine(appDir, candidate);
                if (File.Exists(fullCandidate))
                {
                    return fullCandidate;
                }
            }

            return "git";
        }

        if (!Path.IsPathRooted(trimmed))
        {
            var relativeCandidate = Path.Combine(appDir, trimmed);
            if (File.Exists(relativeCandidate))
            {
                return Path.GetFullPath(relativeCandidate);
            }
        }

        return trimmed;
    }

    /// <summary>
    /// Normalisasi path repository untuk pencocokan dan injeksi safe.directory Git.
    /// Mengembalikan string kosong untuk path kosong, tidak valid, atau wildcard "*".
    /// </summary>
    public static string NormalizeSafeDirectoryPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var trimmed = path.Trim();
        if (trimmed == "*")
        {
            return string.Empty;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(trimmed);
        }
        catch
        {
            return string.Empty;
        }

        var slashPath = fullPath.Replace('\\', '/');
        var isUnc = slashPath.StartsWith("//", StringComparison.Ordinal);
        slashPath = slashPath.TrimEnd('/');
        if (slashPath.Length == 2 && slashPath[1] == ':')
        {
            slashPath += "/";
        }

        if (isUnc && !slashPath.StartsWith("//", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        return slashPath;
    }

    /// <summary>Periksa apakah output error git menunjukkan pelanggaran kepemilikan direktori.</summary>
    public static bool IsDubiousOwnershipError(string? errorText) =>
        !string.IsNullOrWhiteSpace(errorText)
        && errorText.Contains("dubious ownership", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ganti daftar repository lintas pemilik yang dipercaya secara eksplisit.</summary>
    public void SetTrustedDirectories(IEnumerable<string>? directories)
    {
        lock (_trustedDirectoriesLock)
        {
            _trustedDirectories.Clear();
            if (directories is null)
            {
                return;
            }

            foreach (var directory in directories)
            {
                var normalized = NormalizeSafeDirectoryPath(directory);
                if (!string.IsNullOrEmpty(normalized))
                {
                    _trustedDirectories.Add(normalized);
                }
            }
        }
    }

    /// <summary>Tambahkan satu repository ke daftar trusted directories secara eksplisit.</summary>
    public bool AddTrustedDirectory(string? path)
    {
        var normalized = NormalizeSafeDirectoryPath(path);
        if (string.IsNullOrEmpty(normalized))
        {
            return false;
        }

        lock (_trustedDirectoriesLock)
        {
            return _trustedDirectories.Add(normalized);
        }
    }

    /// <summary>Hapus satu repository dari daftar trusted directories.</summary>
    public bool RemoveTrustedDirectory(string? path)
    {
        var normalized = NormalizeSafeDirectoryPath(path);
        if (string.IsNullOrEmpty(normalized))
        {
            return false;
        }

        lock (_trustedDirectoriesLock)
        {
            return _trustedDirectories.Remove(normalized);
        }
    }

    /// <summary>Periksa apakah path repository termasuk dalam allowlist trusted directories.</summary>
    public bool IsTrustedDirectory(string? path) =>
        TryGetTrustedDirectory(path, out _);

    /// <summary>Ambil salinan terurut daftar trusted directories yang aktif.</summary>
    public IReadOnlyList<string> GetTrustedDirectories()
    {
        lock (_trustedDirectoriesLock)
        {
            return _trustedDirectories
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    private bool TryGetTrustedDirectory(string? path, out string trustedDirectory)
    {
        var normalized = NormalizeSafeDirectoryPath(path);
        if (string.IsNullOrEmpty(normalized))
        {
            trustedDirectory = string.Empty;
            return false;
        }

        lock (_trustedDirectoriesLock)
        {
            if (_trustedDirectories.Contains(normalized))
            {
                trustedDirectory = normalized;
                return true;
            }
        }

        trustedDirectory = string.Empty;
        return false;
    }

    /// <summary>
    /// Suntikkan konfigurasi sesi Git "safe.directory=&lt;path&gt;" lewat environment variable GIT_CONFIG_*
    /// hanya untuk repository yang dipercaya secara eksplisit (menolak wildcard "*"),
    /// agar tetap portabel tanpa mengubah ~/.gitconfig PC host.
    /// </summary>
    public static bool ApplySafeDirectoryEnvironment(IDictionary<string, string?> environment, string? safeDirectory)
    {
        var normalized = NormalizeSafeDirectoryPath(safeDirectory);
        if (string.IsNullOrEmpty(normalized))
        {
            return false;
        }

        var count = 0;
        if (environment.TryGetValue("GIT_CONFIG_COUNT", out var existingCount)
            && int.TryParse(existingCount, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedCount)
            && parsedCount > 0)
        {
            count = parsedCount;
        }

        // Git for Windows memerlukan awalan "%(prefix)/" untuk UNC path (//server/share).
        var gitSafeDirValue = normalized.StartsWith("//", StringComparison.Ordinal)
            ? "%(prefix)/" + normalized
            : normalized;

        environment[$"GIT_CONFIG_KEY_{count}"] = "safe.directory";
        environment[$"GIT_CONFIG_VALUE_{count}"] = gitSafeDirValue;
        environment["GIT_CONFIG_COUNT"] = (count + 1).ToString(CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>Hentikan paksa semua proses git aktif secara sinkron (mis. saat jendela ditutup).</summary>
    public void KillActiveProcesses()
    {
        Process[] snapshot;
        lock (_activeProcessesLock)
        {
            snapshot = [.. _activeProcesses];
        }

        foreach (var process in snapshot)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Proses sudah selesai atau ter-dispose.
            }
        }
    }

    /// <summary>
    /// Jalankan git dengan working directory tertentu menggunakan ArgumentList
    /// agar aman dari bug quoting dan argument injection. Prompt interaktif dimatikan.
    /// </summary>
    public async Task<GitResult> RunGitAsync(
        string workingDirectory,
        IReadOnlyList<string> arguments,
        int timeoutSeconds = 120,
        Action<string>? onLine = null,
        Func<string, bool>? shouldCaptureLine = null,
        CancellationToken ct = default)
    {
        var outputBuilder = new StringBuilder();
        var errorBuilder = new StringBuilder();

        Process? process;
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _gitExePath,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                CreateNoWindow = true,
            };

            // Cegah git / Git Credential Manager menunggu input interaktif sampai timeout.
            startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
            startInfo.Environment["GCM_INTERACTIVE"] = "never";

            // Suntikkan safe.directory khusus untuk repository yang sudah dipercaya secara eksplisit oleh pengguna.
            if (TryGetTrustedDirectory(workingDirectory, out var trustedDirectory))
            {
                ApplySafeDirectoryEnvironment(startInfo.Environment, trustedDirectory);
            }

            foreach (var arg in arguments)
            {
                startInfo.ArgumentList.Add(arg);
            }

            process = new Process { StartInfo = startInfo };
            if (!process.Start())
            {
                process.Dispose();
                return new GitResult(false, -1, string.Empty, "Failed to start git.");
            }

            lock (_activeProcessesLock)
            {
                _activeProcesses.Add(process);
            }

            // Tutup stdin segera supaya git tidak pernah menggantung menunggu input.
            process.StandardInput.Close();
        }
        catch (Exception ex)
        {
            // git tidak ditemukan / working directory tidak ada: laporkan sebagai hasil gagal.
            return new GitResult(false, -1, string.Empty, ex.Message);
        }

        try
        {
            using (process)
            {
                // Baca stdout dan stderr secara bersamaan agar pipe tidak penuh dan proses tidak macet.
                var outputTask = ReadStreamLinesAsync(process.StandardOutput, outputBuilder, onLine, shouldCaptureLine);
                var errorTask = ReadStreamLinesAsync(process.StandardError, errorBuilder, onLine, shouldCaptureLine);

                using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
                try
                {
                    await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Timeout atau dibatalkan: bunuh seluruh tree proses dengan batas tunggu aman.
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                        // Proses sudah mati duluan.
                    }

                    try
                    {
                        using var killWaitCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        await process.WaitForExitAsync(killWaitCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        // Hindari menggantung jika sub-proses menahan handle.
                    }

                    await Task.WhenAny(Task.WhenAll(outputTask, errorTask), Task.Delay(2000)).ConfigureAwait(false);
                    var exitCode = process.HasExited ? process.ExitCode : -1;
                    var message = ct.IsCancellationRequested
                        ? "Git command was cancelled."
                        : "Git command timed out.";
                    return new GitResult(false, exitCode, outputBuilder.ToString(), message);
                }

                await Task.WhenAll(outputTask, errorTask).ConfigureAwait(false);
                return new GitResult(process.ExitCode == 0, process.ExitCode, outputBuilder.ToString(), errorBuilder.ToString());
            }
        }
        finally
        {
            lock (_activeProcessesLock)
            {
                _activeProcesses.Remove(process);
            }
        }
    }

    /// <summary>
    /// Ambil nama folder dari URL repo: buang query/fragment, trailing '/', akhiran ".git",
    /// prefix URL/SSH, dan karakter nama file ilegal Windows. Fallback "repo".
    /// </summary>
    public static string SuggestFolderName(string repoUrl)
    {
        if (string.IsNullOrWhiteSpace(repoUrl))
        {
            return "repo";
        }

        var trimmed = repoUrl.Trim();
        var queryOrFragment = trimmed.IndexOfAny(['?', '#']);
        if (queryOrFragment >= 0)
        {
            trimmed = trimmed[..queryOrFragment];
        }

        trimmed = trimmed.TrimEnd('/', '\\');
        if (trimmed.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^4];
        }

        // Segmen terakhir setelah '/', '\', atau ':' adalah nama repo.
        var cut = Math.Max(trimmed.LastIndexOf('/'), Math.Max(trimmed.LastIndexOf('\\'), trimmed.LastIndexOf(':')));
        var rawName = cut >= 0 ? trimmed[(cut + 1)..] : trimmed;

        // Bersihkan karakter ilegal nama file Windows.
        var sanitized = new StringBuilder(rawName.Length);
        foreach (var ch in rawName)
        {
            if (Array.IndexOf(InvalidFileNameChars, ch) < 0)
            {
                sanitized.Append(ch);
            }
        }

        var name = sanitized.ToString().Trim().TrimEnd('.');
        return !IsValidFolderName(name) ? "repo" : name;
    }

    /// <summary>Pastikan nama folder clone aman (satu segmen folder, tanpa traversal / karakter ilegal / reserved Windows).</summary>
    public static bool IsValidFolderName(string folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName))
        {
            return false;
        }

        // Tolak spasi/titik di akhir atau nama traversal/path bersegmen.
        var trimmed = folderName.Trim();
        if (trimmed.EndsWith('.')
            || trimmed is "." or ".."
            || Path.IsPathRooted(trimmed)
            || trimmed.Contains('\\')
            || trimmed.Contains('/')
            || trimmed.IndexOfAny(InvalidFileNameChars) >= 0)
        {
            return false;
        }

        // Tolak nama device reserved Windows (CON, PRN, AUX, NUL, COM1-9, LPT1-9), termasuk dengan ekstensi (mis. CON.txt).
        var dotIndex = trimmed.IndexOf('.');
        var baseName = dotIndex >= 0 ? trimmed[..dotIndex] : trimmed;
        if (WindowsReservedNames.Contains(trimmed) || WindowsReservedNames.Contains(baseName))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Cari semua subfolder di root yang berisi .git (folder maupun file worktree/submodule),
    /// lalu refresh tiap repo secara paralel terbatas.
    /// </summary>
    public async Task<List<RepoInfo>> ScanAsync(
        string root,
        Action<string>? onWarning = null,
        CancellationToken ct = default)
    {
        var repos = new List<RepoInfo>();
        if (string.IsNullOrWhiteSpace(root))
        {
            return repos;
        }

        if (!Directory.Exists(root))
        {
            onWarning?.Invoke($"Scan root folder does not exist: {root}");
            return repos;
        }

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                try
                {
                    var gitEntry = Path.Combine(directory, ".git");
                    if (!Directory.Exists(gitEntry) && !File.Exists(gitEntry))
                    {
                        continue;
                    }

                    repos.Add(new RepoInfo
                    {
                        Name = Path.GetFileName(directory),
                        Path = directory,
                        StatusKind = RepoStatus.Unknown,
                        StatusText = "Unknown",
                    });
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    onWarning?.Invoke($"Skipped folder {directory}: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Folder tidak bisa dibaca: laporkan ke log dan kembalikan repo yang sudah terkumpul.
            onWarning?.Invoke($"Cannot read scan root {root}: {ex.Message}");
        }

        repos.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxParallelRefreshes,
            CancellationToken = ct,
        };

        // Objek RepoInfo di sini baru dibuat dan belum ter-bind ke UI, jadi aman diisi sebelum dikembalikan.
        await Parallel.ForEachAsync(repos, parallelOptions, async (repo, token) =>
        {
            var snapshot = await FetchSnapshotAsync(repo.Path, fetch: true, onWarning: onWarning, ct: token).ConfigureAwait(false);
            ApplySnapshot(repo, snapshot);
        }).ConfigureAwait(false);

        return repos;
    }

    /// <summary>
    /// Kumpulkan status satu repo di background thread tanpa memodifikasi RepoInfo secara langsung.
    /// Pemanggil bertanggung jawab memanggil ApplySnapshot di UI thread jika RepoInfo sudah ter-bind.
    /// </summary>
    public async Task<RepoSnapshot> FetchSnapshotAsync(
        string repoPath,
        bool fetch = true,
        Action<string>? onWarning = null,
        CancellationToken ct = default)
    {
        var fetchFailed = false;
        if (fetch)
        {
            // Fetch dulu; kegagalan fetch (mis. offline/auth) dilaporkan ke log, status lokal tetap dihitung.
            var fetchResult = await RunGitAsync(repoPath, ["fetch", "--prune"], 60, ct: ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!fetchResult.Success)
            {
                fetchFailed = true;
                var firstError = fetchResult.Error
                    .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault()?.Trim();
                var repoName = Path.GetFileName(repoPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (IsDubiousOwnershipError(fetchResult.Error))
                {
                    onWarning?.Invoke($"Untrusted repository {repoName}: detected dubious ownership. Click Trust to allow this repository in WideGit.");
                    return CreateUntrustedSnapshot();
                }

                if (onWarning is not null)
                {
                    onWarning(string.IsNullOrEmpty(firstError)
                        ? $"Fetch failed for {repoName} (exit code {fetchResult.ExitCode})."
                        : $"Fetch failed for {repoName}: {firstError}");
                }
            }
        }

        // Satu pemanggilan untuk branch, upstream, ahead/behind, dan jumlah file berubah.
        var statusResult = await RunGitAsync(repoPath, ["status", "--porcelain=v2", "--branch"], 30, ct: ct).ConfigureAwait(false);
        if (!statusResult.Success)
        {
            var firstError = statusResult.Error
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault()?.Trim();
            var repoName = Path.GetFileName(repoPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (IsDubiousOwnershipError(statusResult.Error))
            {
                if (!fetchFailed)
                {
                    onWarning?.Invoke($"Untrusted repository {repoName}: detected dubious ownership. Click Trust to allow this repository in WideGit.");
                }

                return CreateUntrustedSnapshot();
            }

            if (onWarning is not null && !fetchFailed)
            {
                onWarning(string.IsNullOrEmpty(firstError)
                    ? $"Status failed for {repoName} (exit code {statusResult.ExitCode})."
                    : $"Status failed for {repoName}: {firstError}");
            }

            var errorStatusText = string.IsNullOrEmpty(firstError)
                ? "Error — git status failed"
                : $"Error — {firstError}";

            return new RepoSnapshot(
                Branch: string.Empty,
                RemoteUrl: string.Empty,
                HasRemote: false,
                HasUpstream: false,
                HasCommits: false,
                LastCommitHash: string.Empty,
                LastCommitMessage: string.Empty,
                LastCommitDate: string.Empty,
                Ahead: 0,
                Behind: 0,
                IsDirty: false,
                StatusKind: RepoStatus.Error,
                StatusText: errorStatusText,
                IsUntrusted: false);
        }

        var parsedStatus = ParsePorcelainV2Status(statusResult.Output);

        // Remote URL: utamakan origin, fallback ke remote pertama yang tersedia.
        var (hasRemote, remoteUrl) = await GetRemoteUrlAsync(repoPath, ct).ConfigureAwait(false);

        // Commit terakhir (hanya dijalankan jika ada commit).
        var hasCommits = parsedStatus.HasCommits;
        var lastCommitHash = string.Empty;
        var lastCommitMessage = string.Empty;
        var lastCommitDate = string.Empty;

        if (hasCommits)
        {
            var logResult = await RunGitAsync(repoPath, ["log", "-1", "--format=%h%x1f%s%x1f%ci"], 30, ct: ct).ConfigureAwait(false);
            if (logResult.Success)
            {
                var parts = logResult.Output.Trim().Split('\x1f');
                if (parts.Length >= 3)
                {
                    lastCommitHash = parts[0].Trim();
                    lastCommitMessage = parts[1].Trim();
                    lastCommitDate = FormatGitDate(parts[2].Trim());
                }
            }
            else
            {
                hasCommits = false;
            }
        }

        var isDirty = parsedStatus.DirtyCount > 0;
        var ahead = parsedStatus.Ahead;
        var behind = parsedStatus.Behind;
        var hasUpstream = parsedStatus.HasUpstream;
        var isDetached = string.Equals(parsedStatus.Branch, "(detached)", StringComparison.OrdinalIgnoreCase);

        // Tentukan status; urutan prioritas: NoCommits > NoRemote > Dirty > Detached > Diverged > Behind > Ahead > Clean.
        RepoStatus statusKind;
        string statusText;
        if (!hasCommits)
        {
            statusKind = RepoStatus.NoCommits;
            statusText = "No commits";
        }
        else if (!hasRemote)
        {
            statusKind = RepoStatus.NoRemote;
            statusText = "No remote";
        }
        else if (isDirty)
        {
            statusKind = RepoStatus.Dirty;
            statusText = parsedStatus.DirtyCount == 1
                ? "Dirty — 1 file changed"
                : $"Dirty — {parsedStatus.DirtyCount} files changed";
        }
        else if (isDetached)
        {
            statusKind = RepoStatus.Detached;
            statusText = "Detached HEAD";
        }
        else if (ahead > 0 && behind > 0)
        {
            statusKind = RepoStatus.Diverged;
            statusText = $"Diverged (+{ahead}/-{behind})";
        }
        else if (behind > 0)
        {
            statusKind = RepoStatus.Behind;
            statusText = $"Behind {behind}";
        }
        else if (ahead > 0)
        {
            statusKind = RepoStatus.Ahead;
            statusText = $"Ahead {ahead}";
        }
        else
        {
            statusKind = RepoStatus.Clean;
            statusText = hasUpstream ? "Clean" : "Clean (no upstream)";
        }

        return new RepoSnapshot(
            parsedStatus.Branch,
            remoteUrl,
            hasRemote,
            hasUpstream,
            hasCommits,
            lastCommitHash,
            lastCommitMessage,
            lastCommitDate,
            ahead,
            behind,
            isDirty,
            statusKind,
            statusText,
            IsUntrusted: false);
    }

    private static RepoSnapshot CreateUntrustedSnapshot() =>
        new(
            Branch: string.Empty,
            RemoteUrl: string.Empty,
            HasRemote: false,
            HasUpstream: false,
            HasCommits: false,
            LastCommitHash: string.Empty,
            LastCommitMessage: string.Empty,
            LastCommitDate: string.Empty,
            Ahead: 0,
            Behind: 0,
            IsDirty: false,
            StatusKind: RepoStatus.Error,
            StatusText: "Untrusted — dubious ownership",
            IsUntrusted: true);

    /// <summary>Terapkan RepoSnapshot ke objek RepoInfo (panggil di UI thread jika sudah ter-bind).</summary>
    public static void ApplySnapshot(RepoInfo repo, RepoSnapshot snapshot)
    {
        repo.Branch = snapshot.Branch;
        repo.RemoteUrl = snapshot.RemoteUrl;
        repo.HasRemote = snapshot.HasRemote;
        repo.HasUpstream = snapshot.HasUpstream;
        repo.HasCommits = snapshot.HasCommits;
        repo.LastCommitHash = snapshot.LastCommitHash;
        repo.LastCommitMessage = snapshot.LastCommitMessage;
        repo.LastCommitDate = snapshot.LastCommitDate;
        repo.Ahead = snapshot.Ahead;
        repo.Behind = snapshot.Behind;
        repo.IsDirty = snapshot.IsDirty;
        repo.StatusKind = snapshot.StatusKind;
        repo.StatusText = snapshot.StatusText;
        repo.IsUntrusted = snapshot.IsUntrusted;
    }

    /// <summary>Parse output "git status --porcelain=v2 --branch".</summary>
    public static PorcelainStatus ParsePorcelainV2Status(string output)
    {
        var branch = string.Empty;
        var hasCommits = true;
        var hasUpstream = false;
        var ahead = 0;
        var behind = 0;
        var dirtyCount = 0;

        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (rawLine.StartsWith("# branch.oid ", StringComparison.Ordinal))
            {
                var oid = rawLine["# branch.oid ".Length..].Trim();
                hasCommits = !string.Equals(oid, "(initial)", StringComparison.Ordinal);
            }
            else if (rawLine.StartsWith("# branch.head ", StringComparison.Ordinal))
            {
                branch = rawLine["# branch.head ".Length..].Trim();
            }
            else if (rawLine.StartsWith("# branch.upstream ", StringComparison.Ordinal))
            {
                hasUpstream = true;
            }
            else if (rawLine.StartsWith("# branch.ab ", StringComparison.Ordinal))
            {
                var parts = rawLine["# branch.ab ".Length..].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    if (int.TryParse(parts[0].TrimStart('+'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedAhead))
                    {
                        ahead = Math.Abs(parsedAhead);
                    }

                    if (int.TryParse(parts[1].TrimStart('-'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedBehind))
                    {
                        behind = Math.Abs(parsedBehind);
                    }
                }
            }
            else if (rawLine.StartsWith("1 ", StringComparison.Ordinal)
                     || rawLine.StartsWith("2 ", StringComparison.Ordinal)
                     || rawLine.StartsWith("u ", StringComparison.Ordinal))
            {
                // Hanya hitung perubahan pada file yang di-track git (modified/staged/renamed/unmerged).
                // File untracked ("? ", mis. pull.bat lokal) tidak menghalangi git pull --ff-only.
                dirtyCount++;
            }
        }

        return new PorcelainStatus(branch, hasCommits, hasUpstream, ahead, behind, dirtyCount);
    }

    /// <summary>
    /// Clone repo ke destinationPath dengan --progress agar status &amp; persentase bisa dipantau live.
    /// Working directory-nya folder induk tujuan (atau folder temp kalau induknya belum ada). Timeout 10 menit.
    /// </summary>
    public async Task<GitResult> CloneAsync(
        string repoUrl,
        string destinationPath,
        bool depth1,
        bool singleBranch,
        Action<string>? onLine = null,
        Action<CloneProgress>? onProgress = null,
        CancellationToken ct = default)
    {
        var fullDest = Path.GetFullPath(destinationPath);
        var parent = Path.GetDirectoryName(fullDest);
        var workingDirectory = !string.IsNullOrEmpty(parent) && Directory.Exists(parent)
            ? parent
            : Path.GetTempPath();

        var args = new List<string> { "clone", "--progress" };
        if (depth1)
        {
            args.Add("--depth");
            args.Add("1");
        }

        if (singleBranch)
        {
            args.Add("--single-branch");
        }

        // Pemisah "--" mencegah URL/path yang diawali '-' ditafsirkan sebagai opsi git.
        args.Add("--");
        args.Add(repoUrl);
        args.Add(fullDest);

        // Hanya simpan baris non-progres ke result.Error agar kegagalan clone tidak membanjiri Logs.
        static bool ShouldCaptureCloneLine(string rawLine)
        {
            var trimmed = rawLine.Trim();
            return !string.IsNullOrEmpty(trimmed) && !TryParseCloneProgress(trimmed, out _);
        }

        void HandleLine(string rawLine)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            if (TryParseCloneProgress(line, out var progress))
            {
                onProgress?.Invoke(progress);

                // Hanya tulis baris progres ke Logs ketika tahap tersebut selesai agar log tidak banjir.
                if (progress.IsDone)
                {
                    onLine?.Invoke(line);
                }

                return;
            }

            onLine?.Invoke(line);
        }

        return await RunGitAsync(workingDirectory, args, 600, HandleLine, ShouldCaptureCloneLine, ct).ConfigureAwait(false);
    }

    /// <summary>Parse satu baris output progres dari "git clone --progress".</summary>
    public static bool TryParseCloneProgress(string line, out CloneProgress progress)
    {
        var match = CloneProgressRegex().Match(line.Trim());
        if (!match.Success)
        {
            progress = default!;
            return false;
        }

        var stage = match.Groups["stage"].Value.Trim();
        int? percent = null;
        if (match.Groups["pct"].Success
            && int.TryParse(match.Groups["pct"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedPct))
        {
            percent = Math.Clamp(parsedPct, 0, 100);
        }

        var rawDetail = match.Groups["detail"].Value.Trim();
        var isDone = rawDetail.EndsWith("done.", StringComparison.OrdinalIgnoreCase);
        var detail = rawDetail;
        if (isDone)
        {
            detail = detail[..^5].TrimEnd(',', ' ');
        }

        progress = new CloneProgress(stage, percent, detail, isDone);
        return true;
    }

    [GeneratedRegex(
        @"^(?:remote:\s*)?(?<stage>Enumerating objects|Counting objects|Compressing objects|Receiving objects|Resolving deltas|Updating files|Checking out files|Filtering content):\s+(?:(?<pct>\d{1,3})%\s*)?(?<detail>.*)$",
        RegexOptions.IgnoreCase)]
    private static partial Regex CloneProgressRegex();

    /// <summary>Pull fast-forward saja pada satu repo. Timeout 5 menit.</summary>
    public Task<GitResult> PullAsync(RepoInfo repo, CancellationToken ct = default) =>
        RunGitAsync(repo.Path, ["pull", "--ff-only"], 300, ct: ct);

    /// <summary>Ubah tanggal git (%ci, mis. "2026-12-10 03:19:07 +0800") jadi "yyyy-MM-dd HH:mm".</summary>
    public static string FormatGitDate(string gitDate)
    {
        if (DateTimeOffset.TryParse(gitDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        return gitDate.Length >= 16 ? gitDate[..16] : gitDate;
    }

    private async Task<(bool HasRemote, string RemoteUrl)> GetRemoteUrlAsync(string repoPath, CancellationToken ct)
    {
        var originResult = await RunGitAsync(repoPath, ["remote", "get-url", "origin"], 30, ct: ct).ConfigureAwait(false);
        if (originResult.Success)
        {
            return (true, originResult.Output.Trim());
        }

        // Fallback: ambil remote pertama jika repo tidak memakai nama "origin".
        var remotesResult = await RunGitAsync(repoPath, ["remote"], 30, ct: ct).ConfigureAwait(false);
        if (!remotesResult.Success)
        {
            return (false, string.Empty);
        }

        var firstRemote = remotesResult.Output
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault()?.Trim();
        if (string.IsNullOrEmpty(firstRemote))
        {
            return (false, string.Empty);
        }

        var urlResult = await RunGitAsync(repoPath, ["remote", "get-url", firstRemote], 30, ct: ct).ConfigureAwait(false);
        return urlResult.Success ? (true, urlResult.Output.Trim()) : (false, string.Empty);
    }

    /// <summary>
    /// Baca stream per chunk dan langsung flush setiap menemui '\r' maupun '\n',
    /// sehingga progres git (--progress) tampil real-time tanpa jeda satu langkah.
    /// </summary>
    private static async Task ReadStreamLinesAsync(
        StreamReader reader,
        StringBuilder sink,
        Action<string>? onLine,
        Func<string, bool>? shouldCaptureLine)
    {
        var buffer = new char[1024];
        var currentLine = new StringBuilder();
        var lastWasCr = false;

        void EmitLine()
        {
            var line = currentLine.ToString();
            currentLine.Clear();
            if (shouldCaptureLine is null || shouldCaptureLine(line))
            {
                sink.AppendLine(line);
            }

            onLine?.Invoke(line);
        }

        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                var ch = buffer[i];
                if (ch == '\r')
                {
                    EmitLine();
                    lastWasCr = true;
                }
                else if (ch == '\n')
                {
                    if (lastWasCr)
                    {
                        lastWasCr = false;
                    }
                    else
                    {
                        EmitLine();
                    }
                }
                else
                {
                    lastWasCr = false;
                    currentLine.Append(ch);
                }
            }
        }

        if (currentLine.Length > 0)
        {
            EmitLine();
        }
    }
}
