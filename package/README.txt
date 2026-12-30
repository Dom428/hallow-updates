HALLOW UPDATES 1.5 - every app update in one place, using Windows' own winget

WHAT'S NEW IN 1.5
- A new look: neutral black or clean white, rounder corners, the pages as icons in a slim bar on the left (hover for the name).

WHAT'S NEW IN 1.4.2
- Switches, tabs and option buttons work for screen readers and other accessibility tools (before, they only looked switched: nothing was saved).

WHAT'S NEW IN 1.4.1
- Fixed: updates that the Windows app installer keeps offering but that change nothing when tried ("doesn't apply to
  the copy you have", or "updated" while the old version is still listed) no longer come back ticked after every check.
  They wait in a quiet "Can't be updated from here" section with Try again, and return by themselves when a version changes.
- "Doesn't apply" is never counted as updated or called "up to date".

WHAT'S NEW IN 1.4 - A CLEARER UPDATE LIST
- Each update says what kind it is: a "Major update" chip when the first version number changes, otherwise "minor update",
  "small fix" or "new release" on its second line.
- "What's new": the app's own release notes, opened under its row, when its manifest has them (nothing new is downloaded).
- The bottom bar adds up how much the ticked updates download (only sizes the download servers told us).
- Search the list (Ctrl+F, Esc clears) and sort it by name, download size or biggest change.
- Skipping a version or ignoring an app can be undone (Undo, or Ctrl+Z). Ctrl+A ticks every app shown, Ctrl+Enter updates them.

WHAT'S NEW IN 1.3.2
- Fixed: closing the window (the X) could make Hallow Updates crash and leave a crash report instead of quitting.

WHAT'S NEW IN 1.3.1
- Hallow's own dialogs instead of Windows' plain message boxes: questions and notices appear as a card over the dimmed
  window, light and dark, with verb buttons ("Install now" / "Not now"). Stopping updates is red and the safe choice is
  focused; Esc cancels. Same questions, same answers.

WHAT'S NEW IN 1.3
- START WITH WINDOWS (Settings > Tray, off by default): starts Hallow Updates in the tray when you sign in. It's one entry in
  your own startup list (no admin) - the same one Hallow Setup's switch uses, and uninstalling removes it.
- Microsoft Store apps get their own icons on the rows (the app package's logo, read only).

WHAT'S NEW IN 1.2.2
- Update prompts show the full version number (e.g. v1.4.1).

WHAT'S NEW IN 1.2.1 - CLEANER WORDING
- Cleaner wording: Hallow's own names on everyday screens; the parts that power it are listed under Settings > About

WHAT'S NEW IN 1.2
- Real app icons on the rows (from each app's own Windows uninstall entry; a letter tile when there's none).
- Download sizes, shown only when known, and a release-notes button when the app's manifest has a link
  (asks winget, then the download server for the size only - nothing is downloaded). Settings can switch this off.
- UPDATE WHILE IDLE (tray mode, off by default): after 15 minutes without anyone at the PC, updates the apps that updated
  fine before, one at a time, never during a game, and stops when you come back. One summary notification afterwards.
- Reads winget's list as JSON when your winget offers it (the table reader stays as the fallback).
- A "restart Windows to finish" reminder in the tray after updates that need it. Hallow Updates never restarts Windows itself.

WHAT'S NEW IN 1.1
- A cleaner, calmer look matching Hallow Hub: text tabs along the top, borderless rows and cards, quiet buttons, a slim status bar.

HOW TO INSTALL
1. Right-click the zip > Properties > tick "Unblock" > OK
2. Right-click the zip > Extract All
3. Double-click INSTALL.bat (no admin needed)

WHAT IT DOES
- UPDATES: every installed app that has an update, from winget (Windows' App Installer) and the Microsoft Store, with the version
  you have and the new one. Hallow apps' own updates are listed too when Hallow Setup is on this PC.
- Tick some and press "Update selected", or "Update all". They update ONE AT A TIME with live progress, and never while a
  full-screen game runs - the queue waits until the game ends. Pause or cancel between apps.
- RESULTS: updated, app is open (close it and try again), needs admin, failed (with winget's own message).
- IGNORE: skip one version, or ignore an app for good. Settings lists what's ignored.
- HISTORY: every update done, with the result.
- TRAY (optional, off by default): keeps running in the tray, checks once a day (never during a game), and tells you quietly.
  Settings > Tray can start it in the tray with Windows.

NEEDS
winget, which comes with Windows' "App Installer". If it's missing, Hallow Updates tells you how to get it from the
Microsoft Store - it downloads nothing itself.

SAFE BY DESIGN
- Agreements are never accepted for you. If the Microsoft Store source or an app asks you to accept its terms, you see them
  and decide; the Accept button applies to that one source or that one app.
- Hallow Updates never asks for admin. winget asks Windows itself when an app's installer works for every user.

PRIVACY
Everything stays on this PC. Other Hallow apps only see counts (updates available, running, done) - never an app name.

UNINSTALL
Windows Settings > Apps > Hallow Updates > Uninstall. The apps it updated stay as they are.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt.
