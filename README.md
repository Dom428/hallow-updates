# Hallow Updates

Every app update in one place, using Windows' own **winget** (App Installer). It's part of the Hallow family: a normal window, with an optional tray mode, light and dark looks with the Hallow accent, the family pipe, `status.json` (counts only), crash reports that stay on this PC, and updates from GitHub that ask first.

## What's new in 1.5

- **A new look**: neutral black or clean white, rounder corners, the pages as icons in a slim bar on the left (hover for the name). The number on the first icon is how many updates wait. Everything works as before.

## What's new in 1.4.2

- **Switches, tabs and option buttons work for screen readers and other accessibility tools** (before, they only looked switched: nothing was saved).

## What's new in 1.4.1

- **Fixed: updates that keep coming back.** Some apps are offered by the Windows app installer, but trying them changes nothing:
  it says the update doesn't apply to the copy you have (often launchers and games that update themselves), or says it updated
  while Windows still lists the old version. Before, every check offered them again, ticked. Now, when the newest try in your
  history has the same versions as the row and ended that way, the app moves to a quiet, collapsed **"Can't be updated from
  here"** section at the bottom with a plain reason and **Try again**. It isn't ticked or counted (header, Update all, Ctrl+A,
  the tray notice, update while idle, `status.json`) and comes back to the list by itself as soon as the offered or the installed
  version changes. Your past tries count, so it works on the first check. A try that needs a restart, failed, or was declined
  never does this.
- **Honest results**: "doesn't apply" is no longer shown as "Up to date" or counted as updated - Results, History and the tray
  say "wasn't installed", in grey. Older history entries are shown with the new words.
- `status.json` gets `cantUpdateHere` (a count only).

## What's new in 1.4

- **What kind of update it is**: each row says whether it's a **Major update** (a quiet chip: the first version number
  changes, e.g. 144 → 145), a minor update, a small fix, or a new release (calendar versions like 2026.01.13 → 2026.11.23).
  Read from the two version numbers only; nothing is said when they don't tell (unknown versions, ranges like `< 1.2`).
- **What's new, in the list**: when the app's manifest has release notes, the row gets a **What's new** button that opens
  them under the row (tidied and shortened, with a link to the full notes). They come from the same read-only `winget show`
  as 1.2's sizes - no new requests. Settings > Checking's sizes switch covers them too.
- **The total download** of what's ticked, in the bottom bar ("9 apps selected · 134 MB to download (+4 not known)") -
  only sizes the download servers told us are added up.
- **Search and sort**: a search box (Ctrl+F; Esc clears) finds apps by name, id or where they come from, and the list can be
  sorted by name, download size or biggest change (remembered). With a search, "Select all" becomes "Select shown" and the
  bar says how many ticked apps the search hides.
- **Undo for skip / ignore**: skipping a version or ignoring an app says what happened, with **Undo** (Ctrl+Z) - the app
  comes back ticked as it was, and any rule the skip replaced comes back too.
- **Keyboard**: Ctrl+F search, Ctrl+A tick every app shown, Ctrl+Enter update the ticked apps, Ctrl+Z undo a skip, F5 check again.
- `status.json` gets `majorUpdates` (a count only).

## What's new in 1.3.2

- **Fixed: a crash on quit.** Closing the window called Quit while WPF was still closing it, and Quit closed the window again ("Cannot ... Close ... while a Window is closing"). Quit now runs right after the close, and a test closes the window the way the X does.

## What's new in 1.3.1

- **Hallow's own dialogs instead of Windows' plain message boxes**: the update prompt, "Close while updating?" and notices now
  appear as a card over the dimmed window (a small card of its own in tray mode), in light and dark, with verb buttons
  ("Install now" / "Not now", "Close and stop the rest" / "Keep updating"). Stopping updates is red and the safe choice is
  focused; Esc cancels, Enter picks the focused button. Same questions, same answers.

## What's new in 1.3

- **Start Hallow Updates in the tray with Windows** (Settings > Tray, off by default): one value in your own startup list,
  `HKCU\...\CurrentVersion\Run\HallowUpdates = "<exe>" --tray` - the same value Hallow Setup's switch writes and the uninstaller
  removes, so both switches always agree. No admin. If Windows would start a copy from another folder, Settings says so.
  `status.json` gets `startWithWindows`.
- **Microsoft Store rows get icons**: the package's own logo, found in Windows' list of your app packages (read only) and its
  `AppxManifest.xml` (the sharpest scale of its logo, never a high-contrast one). A Store app with a classic installer still uses
  its Uninstall entry's icon; apps without either keep the letter tile.

## What's new in 1.2.2

- Update prompts show the full version number (e.g. v1.4.1).

## What's new in 1.2.1

- Cleaner wording: Hallow's own names on everyday screens; the parts that power it are listed under Settings > About.
  Everyday screens say "the Windows app installer" instead of winget; error messages keep the technical part after "Details:",
  and the commands and app ids you might copy are unchanged.

## What's new in 1.2

- **Real app icons** on the rows: each winget app is matched to its own entry in Windows' Uninstall list (read only) and shows
  that entry's icon. Apps without one keep the letter tile.
- **Download sizes**, shown only when they're known: Hallow Updates asks `winget show` for the new version's installer link,
  then asks the download server for the file size only (one HEAD request, nothing is downloaded). A **release notes** button
  appears on a row when the app's manifest has a link. Settings > Checking can switch both off.
- **Update while idle** (tray mode, off by default): when nobody has used the PC for 15 minutes, Hallow Updates updates the
  apps that updated fine here before, one at a time. It never runs during a game, stops as soon as you come back or a game
  starts, never accepts an agreement, and then shows one summary notification.
- **JSON from winget** when the installed winget offers `upgrade --output json`; the table reader stays as the fallback.
- **Restart reminder**: after updates that need a restart, the Updates page and the tray menu say so, and the tray reminds
  you once a few hours later. Hallow Updates never restarts Windows itself.

## What's new in 1.1

- A cleaner, calmer look matching Hallow Hub: text tabs along the top instead of the sidebar (Settings behind the gear), borderless
  rows and cards, muted section labels, quiet ghost buttons with one accent action per page (Update selected), and a slim status bar.
  Same features, settings, pipe commands and status.json.

## What it does

- **Updates**: every installed app that has an update, read from `winget upgrade`. For each one you see the name, the version you have, the new version, and where it comes from (winget, or the Microsoft Store via `msstore`). The size is shown only when it's known (see "Sizes, release notes and icons" below).
  - Apps that winget keeps for *explicit targeting* are marked "Explicit". They can be ticked, but "Update all" leaves them out, the same as `winget upgrade --all` does.
  - Apps whose installed version winget can't read are shown only when **Include unknown versions** is on.
  - Pinned apps (`winget pin`) are counted and left alone.
- **Hallow apps**: each Hallow app's own update (its GitHub release against the installed version), taken from Hallow Setup's `--list --check --json`. This section appears only when Hallow Setup is on this PC. Hallow Updates looks for it in `%LOCALAPPDATA%\Programs\Hallow Setup`, `Downloads\Hallow.Setup\Hallow Setup` and a few other known places. Hallow Updates itself is left out of the list, because Settings > About updates it. Hallow Toolkit installs as admin, so for that one it points you to Hallow Setup.
- **Update one, the selected ones, or all**: each app runs `winget upgrade --id <id> --exact --source <source> --silent --disable-interactivity` (Hallow apps run `HallowSetup.exe --update <App> --quiet`).
  - Apps update one at a time, with live progress ("Downloading 12 MB / 31 MB", "Installing").
  - Nothing updates while a full-screen game runs. The queue waits until the game ends.
  - Pause and Cancel take effect between apps, so an installer that has started is never stopped half-way.
- **Results**:
  - Updated, or updated but Windows needs a restart.
  - The app is open: close it and press Try again.
  - Needs admin, or Windows' admin prompt was declined.
  - Needs your OK (an agreement).
  - Failed, with winget's own message. Paths are scrubbed from it.
- **Ignore**: skip one version (the app shows again when a newer version comes out), or ignore an app for good. Settings lists everything you ignored, with "Stop ignoring".
- **History**: every update done, with the versions and the result (`%LOCALAPPDATA%\HallowUpdates\history.json`, newest 500).
- **Tray mode** is optional and off by default. You turn it on with `--tray` or with Settings > "Keep running in the tray". Settings >
  "Start Hallow Updates in the tray with Windows" (1.3, off by default) starts it that way when you sign in. In tray mode Hallow Updates:
  - checks once a day, and never while a game runs;
  - shows one quiet notification when updates are available, and doesn't repeat it for the same set of updates;
  - after updates that need a restart, shows "Restart Windows to finish" in its menu and reminds you once, 4 hours later
    (never during a game);
  - can **update while idle** (Settings > Tray, off by default). This works only in tray mode. It starts only when nobody
    has used the PC for 15 minutes and no game is running, at most once an hour. It takes only winget apps whose last update
    here was "Updated": no Hallow apps, no explicit-targeting apps, no unknown versions, and none whose last try failed or
    needed a restart. Before each app it checks again, so a game starting or you coming back leaves the rest for later. It
    never accepts an agreement. When it's done, one notification sums it up ("While you were away: 2 of 3 apps updated").

### If winget is missing

The Updates page explains that winget comes with **App Installer** from the Microsoft Store. It has a button that opens App Installer's Store page. Hallow Updates never downloads anything itself.

## Safety rules (in the code, and tested)

- **Agreements are never accepted automatically.**
  - Hallow Updates never passes `--accept-source-agreements` or `--accept-package-agreements` on its own.
  - When winget says a source needs its agreements (usually `msstore`), the Updates page shows the agreement text and links. The other sources are still listed, by asking the `winget` source alone. The **Accept msstore agreements** button runs `winget upgrade --source msstore --accept-source-agreements` once, for that source only, and winget remembers the answer.
  - When an app's license must be accepted, its result shows the license text. **Accept and update** runs that one app again with `--accept-package-agreements`.
- **Never elevates.** The app runs as you (manifest `asInvoker`), and winget is started without the shell, so Hallow Updates can't ask for admin. When a machine-wide installer needs admin, winget asks Windows for it itself.
- **Never while a game runs.** A game counts as running when Windows reports a full-screen app (SHQueryUserNotificationState), or when a program runs from a game library (Steam libraries, XboxGames, Epic, Riot, EA, Ubisoft, `<drive>:\Games`). This is the same rule Hallow Display and Mixer use.
- Every process call goes through `IProcessRunner`. Tests, test mode and `--snap` use fakes, and the real runner refuses to run in test mode.

## Sizes, release notes and icons

- **Sizes and release notes** (`src\Details.cs`, on by default, Settings > Checking):
  - For each winget-source app, Hallow Updates runs `winget show --id <id> --exact --source <source> --version <new> --disable-interactivity` (read only).
  - From that output it reads `Installer Url` and `Release Notes Url`.
  - It sends one HTTPS `HEAD` request to the installer URL and uses its `Content-Length`. A web page (`text/html`), an error or no length means no size is shown.
  - Each app version is asked about once per run. Microsoft Store apps, Hallow apps and ids winget cut short are left out.
- **Icons** (`src\AppIcons.cs`):
  - Hallow Updates reads `DisplayName`, `DisplayIcon` and `DisplayVersion` from `HKLM` / `HKCU \SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall` (64- and 32-bit views). It only reads them.
  - A row matches an entry by its exact name, then by the name without versions, architecture and brackets, then (for a name winget cut short) by its prefix. When several entries match, the installed version decides. If it's still unclear, no icon is used.
  - The icon is taken from the `.ico` file, or by index from the `.exe` / `.dll`. Nothing is run.
- **Store logos** (`src\StoreIcons.cs`, 1.3):
  - A Microsoft Store row is matched to one of your app packages, listed (read only) under `HKCU\Software\Classes\Local Settings\
    Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages`: its `AppxManifest.xml` gives the display name (an
    `ms-resource:` name is read through Windows' `SHLoadIndirectString`) and `<Logo>`. Framework and resource packages are skipped.
  - The match is the exact name, then the name without versions / architecture / brackets. Packages of one app (an old version
    still listed) are fine - the installed version wins, else the newest; two different apps with the same name get no icon.
  - The logo file is the `<Logo>` itself, or its sharpest `scale-*` / closest `targetsize-*` (48 px and up) variant; high-contrast
    variants and paths outside the package are never used. No package logo: the Uninstall entry's icon, then the letter tile.

## How winget's output is read

When the installed winget lists `--output json` for `upgrade` in `winget upgrade --help` (asked once, read only), the list is read from `winget upgrade --output json`. If that output isn't readable JSON, JSON is switched off for the rest of the run. Source agreements and errors always go through the table path below. Older wingets have no JSON output for `upgrade`, so Hallow Updates parses the table (`src\Winget.cs`):

- Columns are found from the header's start positions in **display cells**. CJK and fullwidth characters count as two cells, just as winget counts them.
- Spinner frames, `\r` progress bars, backspaces and VT escape codes are removed first.
- Names and ids that winget cut short (ending in `…`) are kept and marked. An id that was cut short gets its full id from `winget export` (read only) when exactly one id matches. Otherwise that app can't be targeted.
- Rows that don't line up with the header (every column must end in a space) are read by tokens from the right instead. `< 1.2.3` versions are kept whole.
- These lines are recognised:
  - the "x upgrades available." footer;
  - the "require explicit targeting" section, which starts a second table;
  - the "have version numbers that cannot be determined" note;
  - the "have pins that prevent upgrade" note;
  - "No available upgrade found" (the same as nothing to update);
  - error codes.
- Results come from winget's return codes (0x8A15xxxx, plus 0x80070005 and 0x800704C7) and its messages.

## Command line and the family pipe

```
HallowUpdates.exe                  the window (a second start brings the first one up)
HallowUpdates.exe --tray           tray mode for this run: no window at start, daily check, one quiet notification
HallowUpdates.exe --cmd <line>     a pipe command; prints the reply (exit 0 ok, 1 error, 2 not running)
HallowUpdates.exe --snap <folder>  developer PNGs of every page, dark and light, 1200 / 944 px, from a made-up PC
```

The pipe is `\\.\pipe\HallowFamily.Updates.<user>`. Only this Windows user can open it, and never over the network. It returns counts and states only, never an app name, id, version or path.

| line | reply |
|---|---|
| `ping` | `ok {"app":"Updates","version":"1.0","look":"dark"}` |
| `status` | `ok <the same JSON as status.json>` |
| `open [updates\|progress\|history\|settings]` | `ok` (brings the window up on that page) |
| `check` | `ok` (looks for updates now, read only) / `error busy updating` / `error winget missing` |
| `menu` / `invoke <id>` | Hallow Hub's menu: updates, progress, history, check, settings |
| `quit` | `ok`, or `error busy updating` while updates are being installed |

`%APPDATA%\HallowUpdates\status.json` has these fields: `app`, `version`, `updated`, `running`, `wingetFound`, `updatesAvailable`, `wingetUpdates`, `storeUpdates`, `hallowUpdates`, `explicitTargeting`, `ignored`, `ignoreRules`, `unknownVersionHidden`, `pinned`, `agreementsNeeded`, `checking`, `lastCheck`, `updating`, `queued`, `doneThisRun`, `failedThisRun`, `paused`, `waitingForGame`, `gameRunning`, `historyEntries`, `trayMode`, `idleUpdate`, `updatingWhileIdle`, `restartNeeded` (1.2), `startWithWindows` (1.3), `majorUpdates` (1.4), `cantUpdateHere` (1.4.1), `look`, `lastCrash`.

## What Hallow Hub and Hallow Setup need

- **Hallow Hub**:
  - Add "Updates" to the family list. Its pipe is `HallowFamily.Updates.<user>` and its status file is `%APPDATA%\HallowUpdates\status.json`.
  - Show `updatesAvailable`, plus `updating` / `waitingForGame` / `agreementsNeeded` as states.
  - The menu works through `menu` / `invoke`. `check` is a good action for a Hub button.
  - Hub's own "update the family" flow can open Hallow Updates with `open updates`.
- **Hallow Setup**:
  - Add Updates to its catalogue: repo `Dom428/hallow-updates`, exe `%LOCALAPPDATA%\Programs\Hallow Updates\HallowUpdates.exe`.
  - Add an option "Start Hallow Updates in the tray with Windows". It writes `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\HallowUpdates = "<exe>" --tray`, and Hallow Updates' uninstaller already removes that value. From 1.3 Hallow Updates' own Settings > Tray switch writes and reads the same value, so the two always agree.
  - Keep `--list --check --json --out <file>` and `--update <App> --quiet --out <file>` (exit codes 0/1/2/3/4) as they are, because Hallow Updates uses them.
  - Setup may list "Updates" itself. Hallow Updates skips that entry, because its own updater handles it.

## Files

- `%APPDATA%\HallowUpdates`: `settings.json` (look, toggles, ignore list), `status.json`, `crashes\` (newest 20, with paths scrubbed).
- `%LOCALAPPDATA%\HallowUpdates`: `history.json`, plus short-lived temp files from `winget export` and Setup's `--out`, which are deleted right after use.
- Light and dark follow `%APPDATA%\Hallow\theme.json` (`mode`, `accent`) unless Settings > Look says otherwise.

## Build and test

```
.\build.ps1 -Tests        # HallowUpdates.exe + tests\UpdatesTests.exe (csc from .NET Framework 4.8, nothing to install)
.\tests\UpdatesTests.exe  # 410 tests, all on fakes - winget, the registry (Uninstall keys, app packages, the Run key) and the network are never used
.\HallowUpdates.exe --snap snaps
```

- **Test mode**: set `HALLOW_UPDATES_TESTDIR=<folder>`. All data then goes there, and only fakes are used: winget, Hallow Setup, the game check, the Uninstall list, the Store packages, the icons, the size request and the idle check; Start with Windows writes `run-key.json` in that folder instead of the Run key. The real registry readers, the real Run key and the size request refuse to run in test mode (`--snap` keeps its Run key in memory). Put an empty file named `store-agreement` in that folder to see the agreement flow.
- **Fixtures** are in `tests\fixtures`. One is a real read-only `winget upgrade --source winget` (winget 1.29) with app names and versions only. The others are hand-made; `tools\make-fixtures.ps1` writes the table ones.
- **Icons** come from `tools\gen-icons.ps1`, which copies Font Awesome data from the sibling Hallow repos. `tools\make-icon.ps1` draws `src\hallow.ico`.
- **Package**: `package\` holds `INSTALL.bat` / `Install.ps1` (per user, no admin), `Uninstall.ps1`, `README.txt`, and the exe once it is built and copied there.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0).
