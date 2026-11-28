HALLOW UPDATES 1.1 - every app update in one place, using Windows' own winget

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
