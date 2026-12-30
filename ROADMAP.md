# Hallow Updates - roadmap

## 1.5 (this version)
- A new look (Graphite): neutral black or clean white, rounder corners, the pages as icons in a slim bar on the left (`Rail.cs`)

## 1.4.2
- Switches, tabs and option buttons work for screen readers and other accessibility tools (`Switches.cs`)

## 1.4.1
- Updates that winget offers but that change nothing when tried (newest try: same versions, "doesn't apply" or "updated" yet still listed) move to a collapsed "Can't be updated from here" section with a reason and Try again; never ticked or counted; back by themselves when a version changes. `cantUpdateHere` in status.json
- "Doesn't apply" is never counted or worded as updated / up to date (Results, History, tray)

## 1.4
- The kind of change on each row (Major update chip; minor update / small fix / new release in words), from the two version numbers
- "What's new" under a row: the manifest's own release notes (same read-only `winget show` as 1.2), tidied and shortened
- The total download of the ticked apps in the bottom bar (known sizes only, "+n not known")
- Search (Ctrl+F, Esc clears) and sort (name / download size / biggest change, remembered as `SortBy`); "Select shown" while searching
- Undo (Ctrl+Z) after skipping a version or ignoring an app; Ctrl+A / Ctrl+Enter shortcuts
- `majorUpdates` in status.json (a count only)

## 1.3
- "Start Hallow Updates in the tray with Windows" in Settings > Tray (HKCU Run `HallowUpdates` = `"<exe>" --tray`, off by default; the same value as Hallow Setup's switch), `startWithWindows` in status.json
- Icons for Microsoft Store rows: the package's own logo (Windows' app package list and its AppxManifest.xml, read only)

## 1.2.2
- Update prompts show the full version number

## 1.2.1
- Cleaner wording: Hallow's own names on everyday screens ("the Windows app installer", "the update server"); the parts that power it are listed under Settings > About

## 1.2
- Real app icons for winget rows (matched to the same app's Uninstall-key DisplayIcon; letter tile otherwise)
- Download sizes where winget can tell (`winget show` installer URL + one HEAD request), shown only when known
- Per-app notes: a release-notes link from `winget show` when the manifest has one
- "Update while idle" in tray mode (off by default; never during a game; only apps that updated fine before; one at a time; one summary notification)
- `winget upgrade --output json` when the installed winget offers it - the table parser stays the fallback
- A "restart needed" reminder in the tray after updates that ask for it

## 1.1
- A cleaner, calmer look matching Hallow Hub: text tabs, borderless rows and cards, quiet buttons, a slim status bar.

## 1.0
- winget `upgrade` list parsed by display-cell columns (truncation, unicode, explicit / pinned / unknown sections, footers, errors)
- Update one / selected / all, one at a time, live progress, pause / cancel between apps, never during a full-screen game
- Source and package agreements shown to the user - accepted only by the user's click, for that one source / app
- Results from winget's codes and messages (needs admin, admin declined, app open, restart, failed)
- Ignore list (one version / every version), include-unknown toggle, history
- Hallow apps' own updates through Hallow Setup (`--list --check --json`, `--update <App> --quiet`)
- Optional tray mode with a daily check and one quiet notification
- Family pipe (counts only), status.json, theme.json light / dark + accent, crash reports, self-updater, `--snap`

## Next
- Hallow Setup 1.26 and Hallow Hub 2.31 pick up 1.3's `startWithWindows` / restart / idle fields (Setup and Hub already list Updates); Hub could also show 1.4's `majorUpdates` and 1.4.1's `cantUpdateHere`
- Check the JSON reader against winget's real `upgrade --output json` once it ships, and adjust the key names if needed
