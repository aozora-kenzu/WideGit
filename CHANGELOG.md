# Changelog — WideGit

## [0.1.6] - 2026-12-15

- Security: replaced automatic `safe.directory=*` wildcard injection with an explicit per-repository `TrustedDirectories` allowlist stored portably in `settings.json` (still without modifying `~/.gitconfig`), rejecting wildcards and supporting Windows UNC paths via `%(prefix)/`.
- Added: explicit **Trust** button on repository rows that fail with Git `dubious ownership`, plus a **Trusted cross-owner repositories** section in **Settings** with **Remove** actions to revoke trust at any time.
- Fixed: automatic `settings.json` saves when changing or picking `ScanRoot` now log errors and display an error toast if writing fails (e.g., read-only app directory), matching **Save Settings**.
- Added: unit tests for explicit `safe.directory` path injection, wildcard rejection, UNC formatting, allowlist management, and `dubious ownership` detection (40 tests total).
- Changed: version 0.1.5 -> 0.1.6.

## [0.1.5] - 2026-12-11

- Fixed: repositories owned by a different Windows user/SID or drive no longer fail with `fatal: detected dubious ownership` — WideGit now injects `safe.directory=*` per child `git` process via `GIT_CONFIG_*` environment variables without modifying the host machine's global `~/.gitconfig`.
- Fixed: failed `git status` calls now report an explicit `Error` status (`RepoStatus.Error` with red indicator and error detail) instead of misleadingly showing `No commits`.
- Added: portable Git auto-detection — when `GitExePath` is `git` (default) or empty, WideGit automatically checks for a sibling `PortableGit\cmd\git.exe`, `PortableGit\bin\git.exe`, `git\cmd\git.exe`, `git\bin\git.exe`, or `git.exe` next to `WideGit.exe` before falling back to `PATH`, and supports relative `GitExePath` values next to the executable.
- Added: unit tests for `ApplySafeDirectoryEnvironment` and `ResolveGitExecutable` in `WideGit.Tests`.
- Changed: version 0.1.4 -> 0.1.5.

## [0.1.4] - 2026-12-11

- Added: explicit **Detached HEAD** repository status (`RepoStatus.Detached` with cyan indicator) and skip handling during pull operations.
- Added: `WideGit.Tests` xUnit test suite covering folder name validation, URL folder suggestion, porcelain v2 parsing, clone progress parsing, and git date formatting.
- Added: `.gitignore` and GitHub Actions workflows (`.github/workflows/ci.yml` for automated build/test/publish verification and `.github/workflows/release.yml` for automated portable releases synced with `CHANGELOG.md`).
- Changed: **Update All** now refreshes and fetches remote status first before pulling so `Behind` counts are never stale.
- Changed: typing a valid scan root manually in the toolbar and pressing **Refresh** / `Enter` now persists `ScanRoot` to `settings.json` and keeps `CloneDestination` in sync.
- Changed: improved scan diagnostics — missing scan root folders are reported directly in the status summary and Logs, and folder read/permission errors during scanning are logged as warnings.
- Fixed: duplicate error lines in **Logs** when `git clone` fails.
- Fixed: forced UTF-8 encoding (`StandardOutputEncoding` / `StandardErrorEncoding`) on `git` processes so non-ASCII characters and emoji in commit messages render properly.
- Fixed: hardened clone destination path resolution (`try/catch` around `Path.GetFullPath`) and tightened Windows folder name validation (rejecting trailing dots and reserved device names such as `CON`, `NUL`, `COM1`–`COM9`, `LPT1`–`LPT9`).
- Fixed: prevented orphaned `git.exe` processes when closing the window mid-operation by tracking active git processes and terminating their process trees synchronously on cancellation.
- Fixed: cancelling an in-progress `git clone` now cleans up the partial destination folder (including read-only `.git` files).
- Changed: version 0.1.3 -> 0.1.4.

## [0.1.3] - 2026-12-10

- Added: live clone progress bar and status indicator (`git clone --progress`) showing stage, percentage, and transfer details inside the Clone panel, with indeterminate mode while connecting or scanning.
- Added: dedicated **Logs** tab in the header with **Copy Logs** and **Clear** actions.
- Added: **Cancel** button during active git operations and automatic cancellation of running git processes when the window closes.
- Added: window state persistence in `settings.json` — saves and restores window width, height, position (validated against active screens), and maximized state across restarts.
- Changed: moved **Repositories**, **Logs**, and **Settings** navigation tabs into the frameless header bar, and wrapped Settings in a card layout with a **Browse** button for the scan root.
- Changed: picking a scan root folder via **Browse** now automatically scans repositories without needing to click **Refresh**.
- Changed: removed **Open in Zed** button and `ZedExePath` setting.
- Changed: improved repository scan performance by running refreshes in parallel (up to 4 concurrent) and consolidating status checks into `git status --porcelain=v2 --branch`, with support for `.git` worktree/submodule files and non-`origin` remotes.
- Changed: `Update All` now skips repositories that are already up to date, diverged, or have no upstream branch; version display is now read dynamically from assembly metadata.
- Fixed: untracked files (such as local helper scripts) no longer mark a repository as `Dirty` or block `git pull --ff-only`.
- Fixed: cross-thread `RepoInfo` property mutations by collecting `RepoSnapshot` on background threads and applying updates on the UI thread.
- Fixed: prevented git from hanging on interactive credential prompts (`GIT_TERMINAL_PROMPT=0`, `GCM_INTERACTIVE=never`, closed `stdin`) and hardened argument handling with `ProcessStartInfo.ArgumentList`, `--` separators, and folder name validation.
- Fixed: removed hardcoded local paths from default settings, added atomic `settings.json` saves with error reporting, fixed native memory leak and added retry in `ClipboardService`, and improved single-instance window activation (`IsIconic` check + process-based lookup).
- Fixed: UI layout and styling issues — white flash on nav tab hover, tiny minimize icon (`Stretch="None"`), overlapping `Browse Destination` button in the Clone panel, misaligned commit dates in the repo list, and primary button icon contrast.
- Changed: version 0.1.2 -> 0.1.3.

## [0.1.2] - 2026-12-10

- Added: proper app icon — Tabler `git-branch` on a One Dark panel (#282c34), strokes in One Dark blue (#61afef), as multi-size `Assets/app-icon.ico` (16, 32, 48, 256) plus `Assets/app-icon.png` (256). Wired as the exe icon (`ApplicationIcon` in the csproj) and the window icon (`Icon` in `MainWindow.axaml`), following the McpPilotUI pattern. The header monogram "W" is kept.
- Changed: version 0.1.1 -> 0.1.2.

## [0.1.1] - 2026-12-10

- Fixed: WideGit crashed on startup with `XamlLoadException: No precompiled XAML found for WideGit.App`.
- Root cause: three XAML bindings used the wrong command names. CommunityToolkit.Mvvm `[RelayCommand]` strips the `Async` suffix, so `UpdateAllAsync()` generates `UpdateAllCommand`, not `UpdateAllAsyncCommand`. Fixed the bindings in `Views/MainWindow.axaml`: `UpdateAllAsyncCommand` -> `UpdateAllCommand`, `PullAsyncCommand` -> `PullCommand`, `CloneAsyncCommand` -> `CloneCommand`.
- Fixed: `VerticalScrollBarVisibility` is not a property of `TextBox` — changed to the attached property `ScrollViewer.VerticalScrollBarVisibility` on the log TextBox.
- Fixed 8 obsolete-API warnings (Avalonia 12): `Window.SystemDecorations` -> `WindowDecorations`, and `TextBox.Watermark` -> `PlaceholderText` (7 places).
- Clean build now succeeds with 0 warnings / 0 errors, and both the bin exe and `dist\WideGit.exe` stay alive with the main window open.

## [0.1.0] - 2026-12-10

- Initial release.
- Portable Avalonia .NET 10 single-file exe, One Dark zed.dev style, IoskeleyMono.
- Clone a repo from a pasted URL, with `--depth 1` on by default and `--single-branch`.
- Local repo list: repos found under the scan root, each with branch, last commit and status.
- Pull per repo, and Update All to pull every clean repo in the list.
- Refresh: re-scan the scan root and fetch each repo.
- Open folder in File Explorer, Open in Zed, Copy remote URL.
- Settings: scan root, clone options, git path, Zed path — saved to `settings.json` next to the exe.
- In-app toasts, no browser dialogs.
- `build.bat` builds the portable exe (`dist\WideGit.exe`).
