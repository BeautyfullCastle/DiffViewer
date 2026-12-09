# DiffViewer

A WPF-based side-by-side Git diff viewer for Windows. Compare a working
tree against HEAD or any commit, compare two arbitrary commits, jump
between hunks with keyboard shortcuts, and stage / unstage / revert
individual hunks.

[Download the Windows x64 installer](https://github.com/BeautyfullCastle/DiffViewer/releases/latest/download/DiffViewer-Setup.exe) from the BeautyfullCastle fork.

## Features

- **Side-by-side and inline** diff views (toggle with Ctrl+I), with optional
  word-level intra-line highlights (Ctrl+D), ignore-whitespace (Ctrl+W),
  and show-whitespace (Ctrl+Shift+W) toggles.
- Three launch contexts: **working tree vs HEAD**, **working tree vs any
  commit**, or **two arbitrary commits**.
- **New diff** groups comparisons into working changes, branches and commits,
  stashes, and GitHub pull requests. For branches and commits, choose whether
  to compare two revisions directly or see a branch's changes since it diverged.
- **Review a GitHub pull request** by passing its URL on the command line
  (e.g. `DiffViewer.exe https://github.com/owner/repo/pull/123`). See
  [Pull request review](#pull-request-review) below for setup.
- **Launch directly into a diff context** from a terminal or `git` alias
  with `--repo`, `--left`, `--right`, and optional `--file` flags. See
  [Command-line launch](#command-line-launch).
- File list grouped by working-tree layer (Conflicted, Committed since
  baseline, Staged, Unstaged, Untracked), with three presentation modes —
  full path, repo-relative, or grouped-by-directory — and a status badge
  on each row.
- Hunk navigation by F7 (previous) / F8 (next), Shift+F7/F8 to step by
  file, Ctrl+F7/F8 to step by section, or Alt+Up/Down as screen-reader
  aliases. Toolbar Prev / Next buttons fire the same commands.
- **F1 (or the toolbar `?` button) opens a keyboard cheat sheet**
  listing every shortcut and right-click action, grouped by category
  (View, Navigation, App, Mouse actions). F1 again, Esc, or the
  Close button dismisses it.
- **Stage hunk**, **unstage hunk**, and **revert hunk** from the
  right-click menu on a diff line. Revert prompts with a "Discard this
  hunk from the working tree" confirmation (suppressible).
- Live updates when the working tree changes (Ctrl+L; automatically
  disabled for commit-vs-commit comparisons).
- **Image diff for PNG, JPEG, GIF, BMP, and ICO** files. Binary
  image blobs render as an actual image diff (instead of the generic
  binary placeholder) with three modes: side-by-side, swipe (drag
  anywhere over the canvas), and onion-skin. Added/deleted images
  render full-canvas with the mode controls hidden. ICO files
  render the largest embedded resolution. A header strip shows each
  side's dimensions, byte size, and the byte delta. Reuses the
  existing large-file threshold; over-threshold images fall back to
  the binary placeholder.
- Persistent settings and a **recent launch contexts** dropdown (up to 10
  entries) so jumping back to "working tree of repo X" or "two commits in
  repo Y" is one click.
- Self-contained Windows x64 distribution — no .NET runtime install needed.

## Pull request review

DiffViewer can launch directly into a GitHub pull request's diff:

```text
DiffViewer.exe https://github.com/owner/repo/pull/123
```

The PR's `(merge-base, head)` is resolved into the same kind of two-commit
diff the rest of the app already renders, so every existing affordance —
side-by-side / inline, hunk navigation, stage / unstage / revert,
recents — works on PRs without any new UI to learn.

### One-time setup

1. **Install the [GitHub CLI][gh-cli] and run `gh auth login`.** DiffViewer
   asks `gh` for an OAuth token via `gh auth token` (per-host) on every PR
   load, so the token in DiffViewer always matches the token in your
   terminal. PATs in settings are not supported in v1.
2. **Tell DiffViewer where your clones live.** Open **Settings → Repo
   roots** and add one or more directories whose immediate children are
   git clones (e.g. `C:\Repos`). On a PR launch, DiffViewer scans every
   remote of every clone under those roots — not just `origin` — to find
   one whose remote URL matches the PR's `owner/repo`. SSH and HTTPS URL
   forms are both recognized and matching is case-insensitive.

### Missing-clone dialog

If no matching local clone is found, DiffViewer offers two options:

- **Browse to an existing clone** somewhere else on disk. DiffViewer
  validates that one of its remotes matches the PR's repo (with a
  confirmation when none do — useful when you've renamed remotes), then
  remembers the mapping so the next PR from that repo skips this dialog.
  **This is also how you review PRs against private repos in v1**: clone
  once with `gh repo clone` (where your existing credentials work), then
  point DiffViewer at the path.
- **Clone for me** into a destination you pick. Public repos only in v1;
  private clones go through Browse.

### Refs DiffViewer writes into your clone

To diff a PR head against its base, DiffViewer fetches both into the
local clone under its own refs namespace:

- `refs/diffviewer/pr/N/head` — the PR's head commit.
- `refs/diffviewer/base/<branch>` — the PR's base branch tip.

These are local-only (never pushed) and accumulate over time as you view
PRs. They show up in `git for-each-ref` and are otherwise harmless;
v1 doesn't include a cleanup action.

### Non-goals (v1)

DiffViewer's PR review is a **read-only**, **public-repo-clone-friendly**,
`github.com`-only first cut. The following are deliberate omissions:

- No posting review comments, drafts, or approve / request-changes
  submissions.
- No inline rendering of existing review threads on the diff.
- No "mark file as viewed" state.
- No GitHub Enterprise Server (host plumbing is in place; configuration
  is a follow-up).
- No PAT-in-settings auth — `gh auth login` is the only path in v1.
- No "Clone for me" against private repos — use Browse instead.
- No per-commit diffs inside a PR (only the cumulative 3-dot view).
- No PR metadata (title, author, state) in the window chrome beyond
  what shows up in the recents dropdown.

[gh-cli]: https://cli.github.com/

## Command-line launch

DiffViewer can launch directly into a specific diff context from a
terminal or a `git` alias, bypassing the launch-context picker:

```text
DiffViewer.exe --repo <path>
               --left <commit-ish | WORKING>
               --right <commit-ish | WORKING>
               [--file <repo-relative-path>]
```

- `--repo` — path to the repository. Any directory inside the worktree
  is fine; DiffViewer walks up to the repo root the same way `git` does.
- `--left` / `--right` — either a commit-ish (`HEAD`, `main`, `abc1234`,
  ...) or the literal `WORKING` (case-insensitive) to mean "the working
  tree". Both flags are required.
- `--file` — optional. When supplied, pre-selects that path in the file
  list on launch. Match is case-insensitive against the repo-relative
  path; forward or backward slashes both work.

Errors (missing flag, unresolvable ref, repo not found) print to stderr
and exit with status 1. When DiffViewer was started from a terminal
(`cmd`, PowerShell, Git Bash, Windows Terminal, ...) the messages appear
inline in that terminal; when started from Explorer or a shortcut they
fall back to the existing error dialog. Unknown flags fail loudly — a
silent ignore would just hide difftool-style misconfiguration.

### Control a running window

Use `DiffViewer.exe --control list` to list the process IDs of windows that accept commands.
Pass one of those IDs to control that window. PowerShell can also get the ID when it starts the app.

```powershell
$viewer = (Resolve-Path .\DiffViewer\bin\Release\net8.0-windows\win-x64\DiffViewer.exe).Path
$window = Start-Process $viewer -ArgumentList '--repo "." --left HEAD~1 --right HEAD' -PassThru
& $viewer --control $window.Id status | Out-String
& $viewer --control $window.Id files | ConvertFrom-Json
& $viewer --control $window.Id select 'src/Program.cs' | Out-String
& $viewer --control $window.Id next change | Out-String
& $viewer --control $window.Id theme dark | Out-String
& $viewer --control $window.Id view inline | Out-String
& $viewer --control $window.Id zoom 16 | Out-String
```

| Command | Action |
| --- | --- |
| `status` / `files` | Read the current comparison or list changed files and their layers. |
| `filter [text]` | Filter the file list by path. Omit the text to clear the filter. |
| `select <path> [layer]` | Select a changed file. Give its layer if both staged and unstaged changes exist. |
| `next` / `previous` | Navigate to a change. Add `file` or `section` to navigate by that unit. |
| `back` / `forward` | Restore a previous comparison and file, including the last change viewed in that file. |
| `refs` | List local and remote branches, stashes and the current checkout. |
| `commits <branch-or-sha> [after-sha]` | List up to 50 commits. For later pages use the same tip SHA and the last SHA from the previous page. |
| `side left\|right <commit-ish\|WORKING>` | Replace one side of the comparison. Accepts a branch, commit, tag, stash or the working tree. |
| `refresh` | Refresh the active comparison. |
| `compare --repo <absolute-path> --left <ref> --right <ref> [--file <path>]` | Open another local comparison in the same window. |
| `theme light\|dark` / `view split\|inline` | Change the application theme or text diff layout. |
| `zoom in\|out\|reset\|<size>` | Change the editor font size. Ctrl+wheel over either text view uses the same zoom as Ctrl+plus and Ctrl+minus. |
| `settings get [key]` / `settings set <key> <value>` | Read saved settings or update one value. Strings and enum names accept plain text. Arrays and objects use JSON. |
| `capture <new.png>` | Save the rendered window content as a new PNG, including an open dialog when present. |
| `dialog left\|right\|settings\|new\|shortcuts\|close` | Open a side picker or dialog, or close it. While a picker is open, `capture` saves its contents. |
| `update status\|accept\|later\|skip` | Read the offered version or answer the open update prompt. |

Commands return JSON on standard output. Errors go to standard error and set a nonzero exit code.
In PowerShell, pipe output to `Out-String` or `ConvertFrom-Json` to wait for the GUI executable.
The command channel is a local named pipe restricted to the current Windows user.

Click **Left ▾** or **Right ▾** to browse a branch, pick a specific commit, or select a stash.
**Working changes** appears above the checked-out branch's commits when the other side is a commit.
Browsing a branch leaves the checkout in place. Click a header's short SHA to see commit details.
The **Repository** menu opens other repositories, GitHub pull requests and merge-base comparisons.
Use **Alt+Left**, **Alt+Right**, or the mouse side buttons to move through comparisons and files in this window.

The settings dialog also offers **Application theme** under **Diff appearance**. The default is **Light**.
For a separate local profile, set `DIFFVIEWER_DATA_DIR` in the launching process before starting the window.
The app stores that profile's settings and recent comparisons in the specified directory.

### Hook into `git` as an alias

The simplest way to drive DiffViewer from `git` is a shell alias:

```text
git config --global alias.dv '!f() { DiffViewer.exe --repo "$(git rev-parse --show-toplevel)" --left "${1:-HEAD}" --right "${2:-WORKING}"; }; f'
```

Usage from any clone:

```text
git dv                     # working tree vs HEAD (the default)
git dv main                # working tree vs main
git dv main HEAD           # two-commit diff
```

`DiffViewer.exe` needs to be reachable on `PATH`, or replace it with a
full path (e.g. `"C:/Tools/DiffViewer.exe"`). Git invokes alias bodies
via `/bin/sh` even on Windows, so the `${1:-HEAD}` default-value syntax
works regardless of which shell you launched `git` from.

### A note on `git difftool`

The natural-looking `git difftool` integration doesn't actually fit
DiffViewer's flag form. In `git difftool`'s per-file mode (the default)
Git materializes each side into a temp file under `%TEMP%` and invokes
the configured tool with those file paths as `$LOCAL` / `$REMOTE`;
`--dir-diff` does the same with temp directories. DiffViewer's flag
form expects commit-ish refs against a real repository so it can drive
hunk staging, history, and the recents list — snapshot files outside
any clone don't carry that context. Use the `git dv` alias above
instead.

## Requirements

- Windows 10 or later, **x64**. Windows on ARM users need x64 emulation or a
  from-source build until an arm64 release is published.
- ~145 MB on disk for `DiffViewer.exe`, plus a few extra MB extracted to
  `%TEMP%` on first run (the bundled .NET 8 runtime and native Git
  libraries make the single-file exe large).

### First launch

The single-file exe extracts bundled native libraries to `%TEMP%` on first
launch. Some AV products briefly scan during this step, so the very first run
may take a few extra seconds. Subsequent launches are fast.

## Install

Two download options on the [Releases page]:

1. **DiffViewer-Setup.exe** installs the app for your Windows account, adds a
   Start Menu shortcut, and puts `diffviewer` on your `PATH`. By default,
   the app asks before downloading a new version from this fork. You can
   update now, decide on a later launch, or skip that version. Change the
   update mode in **Settings → Updates**.
2. **DiffViewer-portable.exe** runs directly from the downloaded file.
   Accepting an update opens the fork's release page. Download the new
   portable executable there.

Windows SmartScreen may show a warning the first time you launch
either binary — click **More info** → **Run anyway**. Neither
artifact is currently code-signed (see
[CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md)).

### Command line

After installing via `DiffViewer-Setup.exe`, you can launch the app by
name from a terminal:

```pwsh
diffviewer                       # diff the repo in the current directory
diffviewer C:\path\to\repo       # diff a specific repo (working tree vs HEAD)
diffviewer C:\path\to\repo HEAD~1  # working tree vs a commit
```

The installer adds `%LocalAppData%\BeautyfullCastle.DiffViewer\current` to your per-user
`PATH`. Two notes:

- **Open a new terminal** after installing — already-running terminals
  (cmd, PowerShell, Windows Terminal tabs, IDE consoles) keep their old
  environment until restarted.
- This applies to the **Setup** install only. The portable exe isn't on
  `PATH`; invoke it by full path, or add its folder yourself.

Uninstalling DiffViewer removes the `PATH` entry. Your existing
`%VAR%`-style entries are preserved untouched.

## Build from source

Requires the .NET 8 SDK or newer.

- Day-to-day development: `dotnet build -c Release`
- Run the test suite: `dotnet test`
- Produce a release-equivalent single-file exe locally:
  `dotnet publish DiffViewer\DiffViewer.csproj -c Release -o publish`
  (matches what the release workflow does on tag push)

The publish settings (single-file, self-contained, native-libraries-bundled)
live in `DiffViewer/DiffViewer.csproj`.

## Releases

Add the release notes under `## [X.Y.Z]` in `CHANGELOG.md` and push the
release commit to this fork's `master` branch. Create an annotated
`vX.Y.Z` tag on that commit and push the tag to `BeautyfullCastle/DiffViewer`.
The tag push starts the [release workflow]. It builds the Windows installer,
portable app, and update packages, then publishes them with the matching
changelog section.

[release workflow]: https://github.com/BeautyfullCastle/DiffViewer/actions/workflows/release.yml

## History

DiffViewer started life inside the [geevensingh/DevTools][devtools] personal
toolkit monorepo and was extracted into its own repo so releases could be
distributed without mixing in unrelated tools' version history. The full
commit history from DevTools was preserved via `git filter-repo`.

## License

[MIT](LICENSE).

[Releases page]: https://github.com/BeautyfullCastle/DiffViewer/releases/latest
[devtools]: https://github.com/geevensingh/DevTools
