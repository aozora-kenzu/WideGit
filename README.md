# WideGit

Portable Windows Git clone/pull manager — clone, scan local repos, pull
and update all from one window, no install, no PowerShell.

- **Portable single exe** — Avalonia .NET 10, win-x64, self-contained.
  No install, no WebView2. Config lives in `settings.json` next to the exe.
- **One Dark (zed.dev) style** with IoskeleyMono, frameless custom header
  with inline navigation tabs, drawn vector window buttons, animated buttons,
  and in-app toasts.

## Features

- **Clone with live progress** — Paste a repo URL and clone it into the
  chosen destination folder with a real-time progress bar and status
  indicator (`git clone --progress`). `--depth 1` and `--single-branch`
  are on by default so big repos stay small, and cancelling a clone
  automatically cleans up the partial folder.
- **Local repo list** — All Git repos found under the scan root (including
  worktrees/submodules), each with its current branch, last commit hash,
  date, message, and status (clean / dirty / behind / ahead / diverged /
  detached HEAD / error).
- **Auto-scan & auto-save scan root** — Choosing a scan root via **Browse**
  automatically scans and fetches repositories, and typing a valid scan root
  in the toolbar and pressing **Refresh** / `Enter` saves it to `settings.json`
  and keeps the clone destination in sync.
- **Pull per repo** — Pull one repo (`git pull --ff-only`) with a single click.
- **Update All** — Fetches the latest remote status first, then pulls every
  clean repository that is behind upstream, one after another, with a
  **Cancel** button to stop long operations safely.
- **Refresh** — Re-scan the scan root and `git fetch --prune` each repo in
  parallel so the branch, last commit, and status stay up to date.
- **Open folder** — Open a repo in File Explorer.
- **Copy remote URL** — Copy a repo's remote URL to the clipboard.
- **Activity Logs** — Dedicated **Logs** tab with full-height output,
  **Copy Logs**, and **Clear** actions.
- **Settings & window restore** — Scan root, clone options, git path, and
  window size/position/maximized state are saved to `settings.json` next
  to the exe.
- **In-app toasts** — Success and error messages appear inside the app,
  never as browser dialogs.

## Quick Start

1. Run `WideGit.exe` — no install, the exe is portable.
2. Click **Browse** (or open **Settings**) and pick the scan root folder
   where your Git repos live; WideGit automatically scans it.
3. Clone a repo: paste its URL into the Clone box and click **Clone**.
4. Click **Update All** to fetch and pull every clean repo that is behind upstream.

## Build & Test

Requires .NET 10 SDK.

```bat
build.bat
```

Output: `dist\WideGit.exe` (portable single file). Copy the exe
anywhere; `settings.json` is created next to it on first run.

Run unit tests:

```bat
dotnet test WideGit.Tests\WideGit.Tests.csproj -c Release
```

## CI & Releases

- **CI (`.github/workflows/ci.yml`)** — Builds Release, runs `WideGit.Tests`,
  and verifies the single-file `win-x64` portable publish on every push and PR.
- **Release (`.github/workflows/release.yml`)** — Pushing a version tag
  (e.g. `v0.1.4`) runs tests, builds the portable `WideGit.exe` and zip archive
  with `SHA256SUMS.txt`, and publishes a GitHub Release with notes synced
  automatically from `CHANGELOG.md`.

## Settings

| Setting | Default | Description |
| --- | --- | --- |
| `ScanRoot` | (empty) | Folder scanned for local Git repos. |
| `Depth1` | `true` | Clone with `--depth 1` (shallow clone). |
| `SingleBranch` | `true` | Clone with `--single-branch`. |
| `GitExePath` | `git` | Path to the git executable (`git` = auto-detects sibling `PortableGit`/`git` folder next to `WideGit.exe`, then falls back to `PATH`; relative paths next to the exe are also supported). |
| `WindowWidth` / `WindowHeight` / `WindowX` / `WindowY` / `WindowMaximized` | auto | Last window size, position, and maximized state restored on next launch. |

## Notes

- WideGit uses the git CLI — it works with Git on `PATH`, a custom path in
  `GitExePath`, or a fully self-contained sibling `PortableGit\` / `git\`
  folder placed next to `WideGit.exe` (zero install on the host PC).
- WideGit injects `safe.directory=*` per child `git` process via
  `GIT_CONFIG_*` environment variables, so repos on external drives or
  created under another Windows user/SID work portably without modifying
  the host PC's global `~/.gitconfig`.
- Dirty repos (uncommitted changes to tracked files) are not pulled —
  commit or stash first, then pull. Untracked local files do not block pull.
- A full clone of a large repo can be over 1 GB (e.g. tabler-icons),
  which is why `--depth 1` is on by default.

## License

MIT — see [LICENSE](LICENSE).
