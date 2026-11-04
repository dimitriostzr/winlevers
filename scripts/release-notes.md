FlosForge WinLevers puts Windows' settings in one place: app permissions for every app at once,
environment variables, startup items, services, firewall, Defender, updates, devices, tweaks,
power, notifications, networks and profiles to share settings. Every setting it changes is shown
first, journaled, and can be put back from History.

**New in 0.2.1:** WinLevers no longer disables or removes a connected keyboard, mouse, USB
controller or the Bluetooth radio, warns over Remote Desktop before a change that would end the
session, and asks before every action that changes something. 0.2.0 brought everything beyond app permissions; see the
[changelog](https://github.com/dimitriostzr/winlevers/blob/main/CHANGELOG.md).

## Download

| File | What it is |
| --- | --- |
| `WinLevers-win-x64-setup.exe` | Installer for Intel and AMD PCs |
| `WinLevers-win-arm64-setup.exe` | Installer for ARM PCs (Snapdragon and similar) |
| `WinLevers-win-x64-portable.zip` | No install: unzip anywhere and run `WinLevers.App.exe` |
| `WinLevers-win-arm64-portable.zip` | The same, for ARM PCs |
| `SHA256SUMS.txt` | Checksums for the files above |

Requires Windows 10 version 1809 or later, 64-bit. Nothing else needs to be installed: the .NET
runtime and the Windows App SDK are included.

The installer installs for everyone into `C:\Program Files\WinLevers` and asks for administrator
rights once; it replaces a 0.1.0 installed for you only. The app itself runs without them and
asks only for a batch of machine-wide changes. The portable zip makes machine-wide changes only
from a folder nobody but you and administrators can change. Uninstalling leaves the journal,
snapshots, profiles and settings in `%LOCALAPPDATA%\WinLevers`, so the record of what the app
changed is not lost.

## First run: the Windows warnings

The builds are not signed with a paid code-signing certificate, so Edge and Windows warn about
them until enough people have downloaded them. Both warnings are SmartScreen's reputation check,
not a sign that anything was found in the file.

1. **Edge, "isn't commonly downloaded":** in the downloads panel choose **⋯ → Keep**, then
   **Show more → Keep anyway**.
2. **Windows, "Windows protected your PC":** choose **More info**, then **Run anyway**.
3. **Portable zip:** before unzipping, right-click it, choose **Properties**, tick **Unblock**
   and choose **OK**.

If Microsoft Defender names a threat instead, don't override it: check the file against
`SHA256SUMS.txt`, or build from source. The
[README](https://github.com/dimitriostzr/winlevers#first-run-the-windows-warnings) has the steps
in full.

Use at your own risk: create a System Restore point before applying changes. See the
[changelog](https://github.com/dimitriostzr/winlevers/blob/main/CHANGELOG.md) for what is in this
version.
