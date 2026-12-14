<div align="center">

<img src="Assets/app-icon.png" alt="WideGit Logo" width="96" height="96" />

<h1>WideGit (v0.1.6)</h1>

<p><strong>Native Portable Windows Git Clone &amp; Pull Manager</strong><br />
Built with <strong>.NET 10</strong> + <strong>Avalonia UI 12</strong> &middot; Zero Edge / WebView2 Overhead &middot; Styled with One Dark (zed.dev) UI &amp; Ioskeley Mono</p>

<p>
  <a href="https://github.com/aozora-kenzu/WideGit/actions/workflows/ci.yml"><img src="https://badges.botsec.dev/github/actions/workflow/status/aozora-kenzu/WideGit/ci.yml?logo=githubactions&amp;logoColor=white" alt="CI" /></a>
  <a href="https://github.com/aozora-kenzu/WideGit/actions/workflows/release.yml"><img src="https://badges.botsec.dev/github/actions/workflow/status/aozora-kenzu/WideGit/release.yml?logo=githubactions&amp;label=release&amp;logoColor=white" alt="Release build" /></a>
  <a href="https://github.com/aozora-kenzu/WideGit/releases"><img src="https://badges.botsec.dev/github/v/release/aozora-kenzu/WideGit?logo=github&amp;logoColor=white" alt="Release" /></a>
  <a href="https://github.com/aozora-kenzu/WideGit/commits/main"><img src="https://badges.botsec.dev/github/last-commit/aozora-kenzu/WideGit?logo=github&amp;logoColor=white" alt="Last commit" /></a>
</p>

<p>
  <a href="LICENSE"><img src="https://badges.botsec.dev/github/license/aozora-kenzu/WideGit?logo=github&amp;logoColor=white" alt="License" /></a>
  <a href="https://github.com/aozora-kenzu/WideGit/releases"><img src="https://badges.botsec.dev/github/downloads/aozora-kenzu/WideGit/total?logo=github&amp;logoColor=white" alt="Total downloads" /></a>
  <img src="https://badges.botsec.dev/badge/Windows-10%2F11-0078D4" alt="Windows 10/11" />
  <img src="https://badges.botsec.dev/badge/.NET-10-512BD4?logo=dotnet&amp;logoColor=white" alt=".NET 10" />
  <img src="https://badges.botsec.dev/badge/Avalonia-12.2-3fb950?logo=avaloniaui&amp;logoColor=white" alt="Avalonia 12.2" />
</p>

<p>
  <a href="https://t.me/AozoraKZ"><img src="https://badges.botsec.dev/badge/Telegram-2CA5E0?logo=telegram&amp;logoColor=white" alt="Telegram" /></a>
  <a href="mailto:aozora@botsec.dev"><img src="https://badges.botsec.dev/badge/Email-D14836?logo=gmail&amp;logoColor=white" alt="Email" /></a>
  <a href="https://botsec.dev"><img src="https://badges.botsec.dev/badge/Website-58a6ff?logo=googlechrome&amp;logoColor=white" alt="Website" /></a>
</p>

<br />

<img src="docs/screenshots/repositories.png" alt="WideGit Main Workspace" width="900" />

</div>

---

## Overview

**WideGit** is a fast, single-file portable Windows desktop utility designed for developers who manage multiple local Git repositories and want one clean window to clone, inspect, pull, and batch-update everything—without installers, PowerShell scripts, registry clutter, or WebView2 overhead.

Built natively on **.NET 10** and **Avalonia UI 12**, WideGit pairs a frameless One Dark (`zed.dev`) interface and **Ioskeley Mono** typography with safe, non-interactive `git` CLI execution, per-process `safe.directory` portability, and automatic sibling `PortableGit` detection.

---

## Screenshots

|                   Activity Logs (`Logs`)                    |                   Portable Settings (`Settings`)                    |
| :---------------------------------------------------------: | :-----------------------------------------------------------------: |
| <img src="docs/screenshots/logs.png" alt="Activity Logs" /> | <img src="docs/screenshots/settings.png" alt="Portable Settings" /> |

---

## Highlights

- **One Dark (zed.dev) Workspace & Ioskeley Mono Typography**
  Frameless custom title bar with inline `Repositories`, `Logs`, and `Settings` tabs, crisp vector window controls, smooth button transitions, non-blocking in-app toasts, single-instance activation, and persistent window geometry + maximized state restoration across multi-monitor setups.
- **Clone with Live Progress & Safe Cancellation**
  Paste any HTTPS or SSH repository URL to auto-suggest a sanitized folder name, monitor real-time `git clone --progress` stages and transfer percentages, keep large repositories compact with `--depth 1` and `--single-branch` enabled by default, and automatically clean up partial destination folders (including read-only `.git` objects) when cancelled.
- **Parallel Repository Scanner & Worktree Support**
  Scans your chosen root folder (including `.git` worktrees, submodules, and non-`origin` remotes), runs `git fetch --prune` up to 4 repositories in parallel, and consolidates status checks via `git status --porcelain=v2 --branch` with full UTF-8 commit message rendering.
- **Smart `Update All` & One-Click Repo Actions**
  **Update All** refreshes remote status first so `Behind` counts are never stale, then fast-forward pulls (`git pull --ff-only`) every eligible clean repository sequentially. Untracked local helper files never mark a repository as `Dirty` or block pulls. Each row also provides instant **Pull**, **Open Folder**, and **Copy URL** actions.
- **100% Portable & Host-Safe Git Execution**
  Uses an explicit per-repository `TrustedDirectories` allowlist stored in `settings.json` and injects `safe.directory=<path>` only for repositories you explicitly trust via the row's **Trust** button (never wildcards, never modifying the host PC's `~/.gitconfig`). Automatically detects a sibling `PortableGit\` or `git\` folder next to `WideGit.exe` before falling back to `PATH`.
- **Hardened Process & Path Safety**
  Uses `ProcessStartInfo.ArgumentList` with `--` separators, prevents interactive credential hangs (`GIT_TERMINAL_PROMPT=0`, `GCM_INTERACTIVE=never`, closed `stdin`), validates Windows folder names (blocking path traversal, trailing dots, and reserved device names like `CON`/`NUL`/`COM1`), and terminates active `git` process trees synchronously on cancel or window close.
- **Dedicated Activity Logs & Atomic Portable Config**
  Full-height `Logs` tab with auto-scroll, **Copy Logs**, **Clear**, and deduplicated clone error reporting. All preferences are saved atomically to `settings.json` right next to `WideGit.exe`.

---

## Repository Status Reference

| Status                         | Meaning                                                                                                  | Pull / `Update All` Behavior                               |
| :----------------------------- | :------------------------------------------------------------------------------------------------------- | :--------------------------------------------------------- |
| **Clean**                      | Working tree is clean and up to date with upstream (`Clean (no upstream)` if no tracking branch is set). | Skipped during `Update All` (already up to date).          |
| **Behind `N`**                 | Local branch is clean and `N` commits behind upstream.                                                   | Pulled automatically via `git pull --ff-only`.             |
| **Ahead `N`**                  | Local branch has `N` unpushed commits and is not behind upstream.                                        | Skipped during `Update All`.                               |
| **Dirty**                      | Tracked files have uncommitted changes (untracked files are ignored).                                    | Skipped safely to avoid overwriting local work.            |
| **Diverged (`+A/-B`)**         | Branch has both local unpushed commits and unseen remote commits.                                        | Skipped safely (requires manual merge/rebase).             |
| **Detached HEAD**              | Repository is checked out to a commit/tag rather than a branch.                                          | Skipped safely.                                            |
| **No remote** / **No commits** | Repository has no configured remote or no commits yet.                                                   | Skipped safely.                                            |
| **Error**                      | `git status` failed (e.g., dubious ownership, corrupted repo, or invalid `git.exe`).                     | Skipped safely; untrusted cross-owner repos show a **Trust** action, and exact errors are shown in status & **Logs**. |

---

## Portable Setup & Directory Layout

Download either the standalone `WideGit.exe` or the portable `WideGit-v0.1.6-win-x64-portable.zip` archive from the GitHub Releases page (verified via `SHA256SUMS.txt`) and place `WideGit.exe` in any writable folder (e.g., `D:\Tools\WideGit\`).

```text
WideGit/
├── WideGit.exe                  # Self-contained .NET 10 single-file executable
├── settings.json                # Created automatically next to the exe on first run
└── PortableGit/                 # (Optional) Drop PortableGit here for zero-install Git CLI
    └── cmd/
        └── git.exe              # Auto-detected before system PATH
```

### Quick Start

1. Run `WideGit.exe` — no installation required.
2. Click **Browse** (or type a folder path and press `Enter` / **Refresh**) to select your scan root folder; WideGit automatically scans, fetches, and saves it to `settings.json`.
3. Paste any repository URL into **Clone repository** and click **Clone** to clone with live progress.
4. Click **Update All** to fetch the latest remote status and pull every clean repository that is behind upstream.

### Settings (`settings.json`)

| Setting                                                                    | Default | Description                                                                                                                                                  |
| :------------------------------------------------------------------------- | :------ | :----------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ScanRoot`                                                                 | `""`    | Root directory scanned for local Git repositories.                                                                                                           |
| `Depth1`                                                                   | `true`  | Clone with `--depth 1` (shallow clone; keeps large repos like `tabler-icons` small).                                                                         |
| `SingleBranch`                                                             | `true`  | Clone with `--single-branch`.                                                                                                                                |
| `GitExePath`                                                               | `"git"` | Path to `git.exe` (`"git"` auto-detects sibling `PortableGit`/`git` folders first, then falls back to `PATH`; relative paths next to the exe are supported). |
| `TrustedDirectories`                                                       | `[]`    | Explicit allowlist of cross-owner repository paths trusted in WideGit (injected per-repository as `safe.directory` without touching `~/.gitconfig`).          |
| `WindowWidth` / `WindowHeight` / `WindowX` / `WindowY` / `WindowMaximized` | auto    | Last window size, screen-validated position, and maximized state restored on next launch.                                                                    |

---

## Build, Test & Publish from Source

### Prerequisites

- Windows 10 / 11 (x64)
- .NET 10 SDK
- Git CLI on `PATH` (or a sibling `PortableGit\` folder)

### Quick Build (`build.bat`)

Builds in Release mode and publishes a self-contained portable single-file executable to `dist\WideGit.exe`:

```bat
build.bat
```

### Manual Commands

```powershell
dotnet test WideGit.Tests\WideGit.Tests.csproj -c Release --nologo
dotnet build WideGit.csproj -c Release --nologo
dotnet publish WideGit.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist --nologo
```

### CI & Automated Releases

- **CI (`.github/workflows/ci.yml`)** — Restores, builds Release (`TreatWarningsAsErrors=true`), runs the `WideGit.Tests` suite, publishes the single-file `win-x64` portable binary, and uploads `WideGit.exe` as a workflow artifact on every push and pull request.
- **Release (`.github/workflows/release.yml`)** — Triggered on pushing a `v*` tag (e.g., `v0.1.6`) or via `workflow_dispatch`; runs unit tests, extracts the matching version's release notes directly from `CHANGELOG.md`, packages `WideGit-<tag>-win-x64-portable.zip` + standalone `WideGit.exe` + `SHA256SUMS.txt`, and publishes the GitHub Release automatically.

---

## Solution Architecture

```text
WideGit/
├── build.bat                    # One-click Release build & portable single-file publish wrapper
├── WideGit.csproj               # .NET 10 + Avalonia 12.2 single-file win-x64 project
├── Program.cs                   # Single-instance mutex & Win32 window activation
├── App.axaml(.cs)               # One Dark resource palette, theme overrides & startup bootstrap
├── Assets/                      # App icon (.ico/.png) & bundled Ioskeley Mono fonts
├── docs/screenshots/            # Application workspace screenshots for documentation
├── Models/
│   ├── RepoInfo.cs              # Observable repository model & RepoStatus enum
│   └── WideGitSettings.cs       # Portable settings.json schema
├── Services/
│   ├── GitService.cs            # Hardened git CLI runner, parallel scanner, porcelain v2 & progress parsers, PortableGit & safe.directory resolver
│   ├── SettingsService.cs       # Atomic settings.json persistence next to executable
│   ├── FolderPicker.cs          # Native Win32 IFileDialog folder picker (no WinForms)
│   └── ClipboardService.cs      # Win32 Unicode clipboard helper with retry & leak protection
├── ViewModels/
│   └── MainViewModel.cs         # MVVM commands, scan/clone/pull orchestration, logs & toasts
├── Views/
│   ├── MainWindow.axaml(.cs)    # Frameless header, Repositories/Logs/Settings views, resize grips & window state persistence
│   └── Converters.cs            # RepoStatus -> One Dark status dot brush converter
├── Styles/
│   ├── Theme.axaml              # One Dark control templates, animations & dark hover overrides
│   └── Icons.axaml              # Tabler outline & window control StreamGeometry icons
├── WideGit.Tests/               # Offline xUnit verification suite (40 tests)
└── .github/workflows/           # Automated CI (ci.yml) & Changelog-synced Release (release.yml)
```

---

## Support & Links

- **Developer:** Aozora Kenzu
- **Organization:** AKZ Team
- **Email:** [aozora@botsec.dev](mailto:aozora@botsec.dev)
- **Website:** [https://botsec.dev](https://botsec.dev)
- **Telegram:** [@AozoraKZ](https://t.me/AozoraKZ)
- **Repository:** [aozora-kenzu/WideGit](https://github.com/aozora-kenzu/WideGit)

---

## License

This project is licensed under the **MIT License** — see the [LICENSE](LICENSE) file for full details.
