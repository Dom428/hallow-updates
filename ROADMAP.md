# Hallow Updates - roadmap

## 1.2.1 (this version)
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
- Hallow Setup: "Start Hallow Updates in the tray with Windows" (HKCU Run `--tray`) and Updates in its catalogue
- Hallow Hub: an Updates tile (updatesAvailable, updating / waiting for a game / agreements needed) and a "Check now" action
- Icons for Microsoft Store rows (they have no Uninstall entry - the package's own logo)
- Check the JSON reader against winget's real `upgrade --output json` once it ships, and adjust the key names if needed
