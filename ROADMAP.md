# Hallow Updates - roadmap

## 1.1 (this version)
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
- Download sizes where winget can tell (`winget show` installer URL + HEAD request), shown only when known
- Real app icons for winget rows (match the Uninstall-key DisplayIcon of the same app)
- "Update while idle" option in tray mode (still never during a game; only apps that updated fine before)
- `winget upgrade --output json` when winget ships it for `upgrade` - keep the table parser as the fallback
- Per-app notes: release-notes link from `winget show` when the manifest has one
- A "restart needed" reminder in the tray after updates that ask for it
