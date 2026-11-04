<p align="center">
  <img src="src/WinLevers.App/Assets/WinLevers.png" width="104" alt="FlosForge WinLevers icon" />
</p>

<h1 align="center">FlosForge WinLevers</h1>

<p align="center">
  <strong>Windows' scattered settings in one place: app permissions for every app at once, tweaks,<br />
  power, services, startup, firewall, updates, devices and shareable profiles.<br />
  See every write before it happens, and put any of it back.</strong><br />
  For Windows 10 and 11. Open source. No accounts, no cloud, no tracking.
</p>

<p align="center">
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-lightgrey.svg" />
  <img alt="Telemetry" src="https://img.shields.io/badge/telemetry-none-success.svg" />
  <img alt="Administrator rights" src="https://img.shields.io/badge/admin%20rights-only%20for%20machine--wide%20changes-informational.svg" />
  <a href="LICENSE"><img alt="MIT licence" src="https://img.shields.io/badge/licence-MIT-blue.svg" /></a>
</p>

<p align="center">
  <a href="https://github.com/dimitriostzr/winlevers/releases/latest"><strong>⬇&nbsp;Download the latest release</strong></a><br />
  Windows 10 and 11 (x64 and Arm) · installer or portable<br />
  <sub>Free, no account. <a href="#first-run-the-windows-warnings">First-run notes</a> · <a href="#build-it-yourself">Build it yourself</a></sub>
</p>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/home-dark.png" />
  <img src="docs/images/home-light.png" alt="Home: shortcuts, tiles for updates, the firewall and recent changes" />
</picture>

<sub>Every picture here is WinLevers' demo mode, on made-up data: see
[Screenshots and demo mode](#screenshots-and-demo-mode).</sub>

---

- [Download](#download)
- [Why](#why)
- [Features](#features)
- [How it works](#how-it-works)
- [Safety](#safety)
- [Privacy](#privacy)
- [Limits](#limits)
- [Build it yourself](#build-it-yourself)
- [Repository layout](#repository-layout)
- [Support](#support) · [Trademarks](#trademarks) · [Licence](#licence)

## Download

Ready-to-run builds are on the [Releases](https://github.com/dimitriostzr/winlevers/releases/latest) page. Pick the file for your system; each link below always fetches the latest version:

| System                      | File | Notes |
| --------------------------- | ---- | ----- |
| Windows 10 / 11             | [`WinLevers-win-x64-setup.exe`](https://github.com/dimitriostzr/winlevers/releases/latest/download/WinLevers-win-x64-setup.exe) | Installs for everyone into `C:\Program Files\WinLevers`, asking for administrator rights once. Replaces a 0.1.0 installed for you only. |
| Windows 11 on Arm           | [`WinLevers-win-arm64-setup.exe`](https://github.com/dimitriostzr/winlevers/releases/latest/download/WinLevers-win-arm64-setup.exe) | The same. |
| Windows, without installing | [`WinLevers-win-x64-portable.zip`](https://github.com/dimitriostzr/winlevers/releases/latest/download/WinLevers-win-x64-portable.zip) or [`…-arm64-portable.zip`](https://github.com/dimitriostzr/winlevers/releases/latest/download/WinLevers-win-arm64-portable.zip) | Unzip into a folder of your own and run `WinLevers.App.exe`. No Start menu entry or uninstaller. Machine-wide changes work only if nobody but you and administrators can change that folder. |

Windows 10 version 1809 or later, 64-bit. Nothing else needs to be installed: the .NET runtime
and the Windows App SDK are included. Uninstalling keeps the journal of what the app changed.

`SHA256SUMS.txt` lists each file's checksum. To check a download, run
`Get-FileHash .\WinLevers-win-x64-setup.exe` in PowerShell and compare the hash with the line in
`SHA256SUMS.txt`.

### First run: the Windows warnings

The builds aren't signed with a paid code-signing certificate, so Edge and Windows warn about
them until enough people have downloaded them. Both warnings come from SmartScreen, the
reputation check built into Windows: they mean the file is unsigned and not yet widely
downloaded, not that anything was found in it. You see each one once.

**1. Edge: "… isn't commonly downloaded"**

1. In the downloads panel, point at the file and choose **⋯ (More actions) → Keep**.
2. Edge asks again: choose **Show more → Keep anyway**.

Chrome and Firefox may ask the same in their own words; choose **Keep**.

**2. Windows: "Windows protected your PC"**

1. Run the installer. On the blue window, choose **More info**.
2. Check that the app name is the file you downloaded and the publisher reads
   **Unknown publisher**, then choose **Run anyway**.

**The portable zip:** unblock it before unzipping, and Windows won't ask again for the files
inside.

1. Right-click the zip and choose **Properties**.
2. On the **General** tab, tick **Unblock** and choose **OK**.
3. Unzip it and run `WinLevers.App.exe`.

**If Microsoft Defender names a threat** instead (for example "Trojan:Win32/…"), don't override
it. Check the file against `SHA256SUMS.txt` as above: unsigned installers are sometimes flagged
by mistake, but if you are unsure, delete the file and [build it yourself](#build-it-yourself)
from the source.
> [!WARNING]
> **Use at your own risk.** WinLevers edits the Windows registry. It is provided as is, without
> warranty of any kind, and the author accepts no liability for any loss arising from its use.
> Take a System Restore point before your first batch: the launch notice has a button for it.

## Why

Windows keeps a per-app choice for each of about three dozen capabilities: camera, microphone,
location, contacts, calendar, screen capture, documents and more. Each has its own page under
_Settings → Privacy & security → App permissions_, with one toggle per app. The GPU preference
lives somewhere else entirely, under _System → Display → Graphics_, where you add apps by hand.

On a machine with a couple of hundred apps, "deny the microphone to everything except three apps"
is an afternoon of clicking, and Windows keeps no record of what you changed and offers no undo.

WinLevers puts every one of those settings, for every app it can find, in one grid. Select as many
apps as you like, choose a value, and apply it to all of them in one batch, after seeing exactly
what will change. Every write is journaled with the value it replaced, so any of it can be put
back.

Two words come up throughout:

- A **lever** is one setting WinLevers manages, such as microphone access or GPU preference.
- A **lens** is the grid filtered to one lever, so you see every app's state for it at a glance:
  allowed, denied or not set.

## Features

### Home

The whole app at a glance, and where it opens. **Shortcuts** you pin, to any page (Connections, a
permission lever, the Journal), one click away; right-click one to remove it. A sentence on how
things stand, then tiles for
updates waiting (and how many are major versions), the firewall, servers other devices can reach,
programs on the internet now, changes this week and Bluetooth batteries, each opening its page. A
**Needs attention** list gathers what deserves a look from every area: the firewall off, a server
such as SSH or Remote Desktop that can be reached, failed updates, new major versions, a batch
with failures, a device to charge. **Recent activity** is a timeline of updates and changes. An
update run in progress shows live, whichever page started it. Status is always an icon and words,
never colour alone. Checking for updates is a button, because it asks winget and Windows Update.

The column of areas on the left can show icons and labels, a compact version of both, or icons
alone (Settings → General → Left column); **Automatic** picks the roomiest that fits the window's
height, so the column does not scroll on a short screen.

### The app grid and lenses

Every desktop app from the uninstall records, and every packaged app Windows has recorded a
permission for, in one sortable grid. Pick a lever under Privacy & permissions to see it across all of
them, with live counts, then select any set of apps and change several levers in one batch.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/apps-grid-dark.png" />
  <img src="docs/images/apps-grid-light.png" alt="The app grid on the Microphone lens, with the apps that are denied tinted" />
</picture>

### Environment variables and PATH

Your user variables, the machine's, the ones Windows sets when you sign in, and the combined set
a program you start now would get, with every %VARIABLE% filled in. Create, edit, rename and
delete user and machine variables; PATH and other semicolon lists get an editor with one entry
per row. The PATH page checks for folders that no longer exist, duplicates, programs hidden by
an earlier folder, %VARIABLES% that are never expanded, empty entries and length, and offers
fixes you tick and review together. Every save shows a diff first and can be undone from History,
and a variable that an installer changed after you opened it is never overwritten.

### Tweaks

A catalogue of 92 well-known changes to how Windows behaves, in twelve groups. **Services** sets
background services Windows does not need on every PC to Disabled (telemetry, error reporting,
Xbox, printing, location, Remote Desktop host, UPnP, internet sharing and more), through the
Service Control Manager, each with what stops working, and puts Windows' own start type back
when turned off. **Notifications** turns them all off, off the lock screen or silent. **Network**
turns off proxy discovery and LLMNR, prefers IPv4 where IPv6 is broken, and stops media
throttling. Then: Explorer (file
extensions, hidden and protected files, recent files, tick boxes, compact view, drive letters,
no sync ads, no "- Shortcut"), the taskbar (left icons, never combine, End task, seconds, badges),
Start and tips (no suggestions, recommendations, welcome screens, silent app installs or lock
screen ads), search (no web results, highlights or history), privacy (advertising ID, diagnostic
data, inking and typing, feedback questions, Recall), security (no AutoRun, AutoPlay, script host
or Remote Assistance), appearance (dark mode, transparency, accent title bars), the system (long
paths, clipboard history, Fast Startup, start-up delay, blue screen details, quicker menus) and
gaming. Search by words or by registry value, or narrow to a group or to what is on. Each shows
whether it is on, off or partly on; hover one to see the exact values. Packages (Quieter Windows,
Search this PC only, Privacy basics, Safer by default, For developers, Tidy taskbar, Feels faster,
Fewer background services, Quieter notifications, Safer on public networks)
tick a set at once. Turning them on or off goes through the same preview, journal and History as
everything else, and Off writes Windows' default back rather than guessing.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/tweaks-dark.png" />
  <img src="docs/images/tweaks-light.png" alt="Tweaks: packages, search and the list of tweaks" />
</picture>

**Import .reg** opens a .reg file and, unlike double-clicking it, shows every value next to what
is there now before anything is written, then applies it as one batch History can undo. Lines it
will not apply (deleting a whole key, multi-string values, hives other than HKCU and HKLM) are
listed with why.

### Power

The power plan in use, plugged in and on battery: when the screen turns off, when the PC sleeps
and hibernates, when hard disks stop, what the lid, the power button and the sleep button do,
what happens when the battery is nearly empty, USB power saving and wake timers, including the
ones Windows keeps in Control Panel's advanced options. Choose values and apply them like any
other change: previewed, without administrator rights, at once, and undoable from History.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/power-dark.png" />
  <img src="docs/images/power-light.png" alt="Power: each setting plugged in and on battery" />
</picture>

### Notifications (in Tweaks)

Every app that has sent a notification on this PC, as Settings lists them, with a readable name
where Windows only keeps an id, when it last notified, and a switch. Switch off the ones you do not
want and apply them as one batch; History puts them back.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/notifications-dark.png" />
  <img src="docs/images/notifications-light.png" alt="Every app that has sent a notification, with a switch each" />
</picture>

### Profiles

A profile is a set of settings to keep and share: tweaks on or off, power settings, built-in
firewall packages and app permissions. **Build or edit** starts from this PC (the tweaks on here
and the packages applied here are ticked) and lets you tick and choose the rest. Profiles are kept
in **Saved profiles**, and **Export** writes a `.winlevers` file to send. Whoever opens it, by
double-clicking it or with **Open a file…**, sees each setting next to what their PC has, with
anything their version does not know, or their PC does not have, shown and left alone. They tick
what to take and apply it as one batch, previewed and undoable from History.

A profile names only settings WinLevers knows (a tweak's id, a power setting's id, a package that
ships with the app, a permission lever), never a registry path, a command or a firewall rule of
its own, so a profile from someone else can do no more than ticking boxes in WinLevers would.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/profiles-dark.png" />
  <img src="docs/images/profiles-light.png" alt="A colleague's profile open for review: each setting next to what this PC has" />
</picture>

### Startup auditor

Everything Windows starts on its own: Run keys and Startup folders, every scheduled task, every
service, and the shell extensions Explorer loads. For each one: what it runs, the file behind it,
whether that file's signature checks out and who signed it, who registered it, and every date on
record. WinLevers also keeps its own record of when it first saw each item, so anything that
appears or disappears between visits is pointed out. Microsoft-signed items can be hidden, but only
when the signature verifies; a program that merely calls itself Microsoft stays in view. Tick items
and switch them off or back on, through the same preview and History as everything else. Switching
off uses Windows' own mechanisms (Task Manager's startup switch, a task's enabled flag, a service's
start type, Explorer's blocked list), so nothing is ever deleted.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/startup-dark.png" />
  <img src="docs/images/startup-light.png" alt="The startup auditor: what runs at sign-in, signed by whom" />
</picture>

### Firewall

**Rules** lists every rule in Windows Firewall with what it allows or blocks, in which direction,
for which program or service, on which ports and networks, and whether it is on; the rules
Windows and Store apps put there are hidden until you ask. Tick rules and switch them off or
on; nothing is ever deleted. The page also says when the firewall is off for any kind of network.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/firewall-rules-dark.png" />
  <img src="docs/images/firewall-rules-light.png" alt="Firewall rules" />
</picture>

Home's **Remote access** card shows SSH, Remote Desktop, file sharing, PowerShell remoting, VNC
and Telnet at a glance. **Overview** answers the questions directly, for the network this PC is on now: is SSH, Remote
Desktop, file sharing, PowerShell remoting, Telnet, FTP, VNC, a web server, a database or the
Docker API listening, for this PC only or for the network, and would the firewall let other
devices in, and from where? Below that: who can reach the internet (Windows' default lets every
program out unless a rule blocks it, and which programs rules keep off), the programs on the
internet right now, the devices connected to this PC right now, and every program waiting for
connections with the rule that decides its fate. It reads Windows' connection tables (as
`netstat -ano` does) and the rules; Store apps' sandbox rules and Wi-Fi Direct's are left out of
the verdicts because they do not apply to ordinary programs.

**Connections** is a live monitor: every TCP connection, sampled every 1, 2, 5, 10 or 30 seconds
(your choice, remembered) while the page is open, with its program, the other end, internet or local network, its state, and when it was
first and last seen. Closed connections stay greyed in the list, so it doubles as a recording;
filter to the internet, search, export, look up host names (off by default: each lookup is a DNS
query), or keep a program off the network in one click. Leaving the page stops sampling.

**Packages** are named sets of block rules, applied and removed together:

- **Keep file sharing on the local network:** no SMB connections to internet addresses, so a
  booby-trapped link cannot make Windows hand your sign-in hash to a server outside.
- **Stop name guessing on the network:** no LLMNR or NetBIOS name lookups, which anyone on the same
  Wi-Fi can answer to capture credentials.
- **Block Remote Desktop into this PC.**
- **No file sharing on public networks.**
- **Keep script hosts offline:** wscript, cscript, mshta and certutil cannot reach the network.
- **Keep a program offline…:** pick any program and WinLevers makes a package that blocks it.

Each card says what it protects against and what it may stop working. Block rules win over allow
rules, so a package can only close things; removing it takes out exactly the rules it added and no
others. Every switch and package goes through the preview, asks once for administrator rights,
and is undone from History.

### Storage

**Space** adds up any drive or folder: what is directly in it, largest first, with each one's share
as a bar, and the fifty largest files anywhere under it. Double-click a folder to go into it; Show
in Explorer opens the folder with the item selected. **Cleanup** measures what is safe to remove
(the Recycle Bin, temporary files, crash dumps, error reports, Edge and Chrome caches, Windows
Update downloads, the Delivery Optimization cache) and empties the ticked ones. Files in use, and
temporary files from the last day, are left alone; a browser's cache waits until the browser is
closed. Your own folders are cleaned straight away; Windows' need administrator rights, asked for
once, and the helper is given category names, never paths.

### Microsoft Defender

Defender's state at a glance: whether the PC is protected, each protection (real-time, behaviour
monitoring, download protection, network inspection, tamper protection) with a tick or a warning,
how old the security intelligence is, and when the last quick and full scans ran. Run a quick,
full or custom scan of a file or folder, or update the intelligence, the same way Windows
Security does, without administrator rights. **Detections** lists every threat Defender still
remembers, with where it was found, how, and what Defender did, and adds them up by category,
severity and week. **Log** reads Defender's own event log into words (scans, detections,
updates, protection changes, health) with filters and search. WinLevers only reads Defender's
switches; changing them is left to Windows Security and tamper protection.

### Network

**Scanner** finds every device on a local network this PC is on: pick the network and press
**Scan**. Each address gets a ping and an ARP request, so devices whose firewall ignores pings
still show up; a /24 takes about ten seconds. Each device found gets its MAC address (marked when
it is a private, made-up one, as phones use), its name if the network's DNS knows it, its ping
time, and the common ports it answers on (SSH, web, file sharing, Remote Desktop, printing,
cameras, Apple and Google devices and more), from which WinLevers guesses what it is: router,
printer, Windows PC, iPhone, camera, NAS. The details pane opens a device's web page, checks its
ports again, and searches the web for its maker by the MAC address. **Tools** pings a host, traces the
route to it, looks up a name, and checks whether a port is open. Nothing is sent until you
press a button; scan only networks you are allowed to.

**DNS** shows which DNS servers each adapter uses and switches the ticked adapters to Cloudflare
(plain, malware-blocking or family), Google, Quad9, AdGuard, OpenDNS, back to automatic, or a
configuration of your own; **Test speed** times each provider from here, **Put back** returns the
last switch, and your configurations can be exported and imported as a file. **Hosts** edits the
hosts file: switch entries on and off, add and remove them, add ready-made packages (social media,
common ad servers, gambling sites) or a block list file as a package, all saved in one go with a
copy of the old file kept and the DNS cache emptied. **Wi-Fi** lists the networks this PC
remembers, shows a network's password (administrator rights) and forgets old ones.

### Networks

Every network this PC has joined, Wi-Fi or cable, connected or not, with when it was first and
last used and whether Windows treats it as public or private. Public hides the PC from other
devices on it; private lets them find it for sharing and casting. Change any of them through one
administrator prompt, journaled and undoable; a work domain's network is left to the domain.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/networks-dark.png" />
  <img src="docs/images/networks-light.png" alt="Known networks, each public or private" />
</picture>

### All devices

Every device Windows has, as Device Manager lists them but readable: grouped by kind, manufacturer,
connection or status, searchable by name, maker or id, with devices that have problems (in Device
Manager's words: "No driver installed", "Disabled", "Not working properly") one tick away, and
devices Windows remembers but that are not connected now another. Each one opens to its driver
(provider, version, date, setup file and service), where it is connected, when it was first
installed and last connected, and its hardware ids, with a search for the exact part or its driver.

Each device can be **restarted**, **disabled** or **enabled**, and **removed**, as Device Manager's
own menu does, through Windows' `pnputil` and one administrator prompt; **Properties** opens
Windows' own properties sheet for it, and its ids and details copy in a click. What Windows needs
to start (system devices, processors, disks and their controllers) is never offered for disabling
or removal while connected, and neither is what you type and point with: keyboards, mice and
other input devices, the USB controllers and hubs they plug into, and the Bluetooth radio, since
a disabled device stays disabled after a restart and could leave no way to switch it back on. **Scan for changes** looks for new hardware, and **Clear left-over
devices** removes, in one go, the USB, Bluetooth, storage and display devices Windows only
remembers, which it sets up again by itself if they come back. These changes are not journaled:
History cannot undo them, and the confirmation for disabling or removing says so before the prompt.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/devices-dark.png" />
  <img src="docs/images/devices-light.png" alt="All devices, grouped by kind, with one open in the details pane" />
</picture>

### USB device history

Every USB device Windows has set up on this PC, connected now or not, grouped into the gadgets you
actually plugged in: what each one can do (keyboard, pointer, storage, network, audio, camera),
when it was first plugged in, last connected and last removed, and every driver Windows installed
for it. Two things are flagged for BadUSB awareness: a device that can type and was plugged in for
the first time since your last visit, and a device that is a keyboard and a drive or network
adapter at once, which ordinary keyboards never are. Read-only; nothing runs in the background.

### Bluetooth

Every Bluetooth device paired with this PC, classic and Low Energy: what it does, its battery as of
its last connection (for devices that report one), when it was paired and last connected, and the
services and drivers Windows installed for it. **Rename** changes the name Windows shows for a
device; it goes through the preview, asks for administrator rights for that one write, and is
undone from History. **Forget** removes the pairing, like Settings does, and cannot be undone: the
device has to be paired again from its own pairing mode, so WinLevers says so and asks first.
Windows does not tell other programs which audio codec a device uses, so the codec is not shown.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/bluetooth-dark.png" />
  <img src="docs/images/bluetooth-light.png" alt="Bluetooth devices with their batteries" />
</picture>

### Installed apps

Every desktop program and Store app, as Settings lists them, with publisher, version, install date
and the size the installer declared; search, show only desktop programs or Store apps, and sort by
name, size, date or publisher. Parts of Windows that cannot be removed are hidden unless asked for.
Tick several (or all, from the box at the head of the list), press **Uninstall**, confirm, and
WinLevers removes them one at a time: Windows Installer programs by product code with no questions,
programs whose installer registered a quiet uninstall the same way, Inno Setup uninstallers with
their silent switches, Store apps through Windows' package manager, and anything else by opening
its own uninstaller for you to step through. Programs installed for every user need administrator
rights, asked for once for all of them. Each row turns orange while it waits and blue while it is
removed, and every result, including a folder an uninstaller left behind, goes in **Removed**.
Uninstalling cannot be undone from History. The details pane shows where an app lives, opens its
folder, and shows exactly the command that would remove it. Apps other things depend on are
flagged: **Essential** ones (the WebView2 and Windows App runtimes, drivers and virtual machine
tools, the Store, App Installer, Windows Security) are locked unless you tick **Allow removing
essential apps**, and **Take care** ones (Visual C++ and .NET runtimes, SDKs, security software,
VPNs) say why, and are named again in the confirmation.

### Default apps

Under Apps: which app opens each everyday file type and link (web, email, documents, images, video,
music, archives), or every type you have chosen a default for, with the program behind it. Change…
opens Windows' own "Select an app" chooser; WinLevers never writes defaults itself, because Windows 11
guards them with a hash and a driver that blocks other programs. A copy is kept, so a default that an
update or installer reset is shown the next time you look.

### Updates

Every update waiting on this PC in one list, instead of the Store, Windows Update and each app's
own updater in turn: desktop and Store apps that winget knows, and what Windows Update offers,
each with the installed and available version: red when the available one is a new major version,
which may change how the app works, orange for a minor one. Tick what to update (optional Windows
updates start unticked), press **Update**, confirm, and WinLevers installs them one at a time
behind a single administrator prompt, apps first and Windows last. Rows waiting their turn turn
orange; the one being updated turns blue and shows the step it is at (downloading, installing),
and each result lands on its row. It can
also ask the Microsoft Store to update all of its apps, including ones winget does not list,
which the Store then does in the background. **Stop after this one** lets the update under way
finish and skips the rest. **Hold** keeps an update unticked and out of the list until released.
Updates cannot be undone from History, and WinLevers never restarts the PC; it says when one is
needed. Many installers start the app when they finish; WinLevers closes what an installer
started, unless that app was already open before the update (Settings can turn this off). An
installer that has Explorer start the app is not seen. The **Log** page keeps every update WinLevers has run: when, from which version to which,
the result, what winget, Windows Update or the Store said, and how long it took. It is written as
each update finishes, so a run that was stopped or cut short is in it too, and it exports like
every other page.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/updates-dark.png" />
  <img src="docs/images/updates-light.png" alt="Updates waiting, apps and Windows in one list" />
</picture>

**What changed** answers "what did that update undo?". It lists Windows Update's history for the
last 45 days (Windows, driver, Defender and other updates, and failures), then compares what
WinLevers set and saw with what is there now: settings WinLevers wrote that hold something else
(tick and **Put the ticked back**, previewed and undoable like any batch), apps it uninstalled that
are installed again, startup items that appeared since the last update, and how many default apps
and environment variables changed, with their own pages to deal with them. Windows does not record
what an update changed, so the page shows the dates side by side and says when an update came after
a setting was made, rather than claiming the update did it.

### Privacy advisor

The permissions that matter most (camera, microphone, location and the like), which apps hold
each one, and a one-click deny for the allowed apps or for those with no setting. A bar shows
the machine's overall privacy posture.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/privacy-advisor-dark.png" />
  <img src="docs/images/privacy-advisor-light.png" alt="The privacy advisor" />
</picture>

### Privacy overview

The first page of Privacy & permissions: an overview of the machine across every lever: how many apps are allowed, denied and not set,
from the latest scan.

### System information

The PC on one page: name, make, model, motherboard, firmware, serial number, boot mode and Secure
Boot; the Windows edition, version, build, install date, uptime, display language and time zone;
the processor, its cores, threads, speed and caches; installed and free memory and each module;
graphics cards and the display; every drive with its free space, and every physical disk with its
media, bus and health; and for each network adapter that is up, its IPv4 and IPv6 addresses,
gateway, DNS servers, DHCP, MAC address and link speed. The battery, when there is one. Search
narrows to any detail; every card copies, the whole page copies or exports, and hardware names have
a search button. **Look up public address** asks api.ipify.org which address the internet sees:
the page's only network request, made only when you press it. Everything else is read from
Windows, and nothing is changed.

### Event logs

Windows' event logs without Event Viewer's maze. Choose the logs (System, Application, Security,
Setup, or any of the thousand others by name), the levels, a time range (the last hour, day, week,
month, or two dates), event ids and sources, and **Read**: Windows filters while it reads, so a
week of System comes back in under a second. Then search what was read, live. Tiles count critical
events, errors and warnings; a chart shows events over time; the top sources and events are one
click from narrowing the list to them. **Highlights** are ready-made reads: unexpected shutdowns,
blue screens, app crashes and hangs, service failures, disk and file-system problems, Windows Update
failures, restarts and shutdowns, failed sign-ins and the week's errors. Every event opens in full,
copies, exports, and has a search button for its event id. The Security log needs WinLevers started
as administrator, and says so.

### Restore points

Under History: whether System Protection is on, the restore points there are, and making one with a
description of your own (one administrator prompt each; Windows' one-a-day limit is lifted for
that call), with Windows' System Protection and System Restore one click away.

### History and rollback

Every batch you have applied, every write in it with the old and new value, and a revert for
the whole batch or a single change. A value changed by something else since is reported and left
alone. **Journal** lists every write across all batches at once, to search by app, setting, key or
reason, narrow to an area, a period or failures, and open in full. **App log** is WinLevers' own
diagnostic log: the faults it caught, with their stacks, never what is on your PC.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/history-dark.png" />
  <img src="docs/images/history-light.png" alt="History and rollback" />
</picture>

### And also

- **Permission profiles:** the privacy overview can still save every explicit app permission to a
  `.json` file and apply it again; Profiles opens those files too.
- **Reports:** every page can be exported as CSV (what it lists, as filtered) or as a Markdown
  report, and **Full report** on Home and on the privacy overview puts every area into one Markdown file: permissions,
  environment variables and PATH, startup items, firewall rules and packages, USB and Bluetooth devices, pending updates and History. A report names programs,
  folders and devices on your PC; it is written only where you save it.
- **App lock:** a passcode in Settings, a Lock button and Ctrl+L, an optional lock after 1 to 60
  minutes without input, and a lock when WinLevers starts. Only a salted hash of the passcode is
  kept, and wrong tries slow down after five. It keeps hands off an open window; it is not a
  security boundary, because anyone who can sign in as you can edit the settings file.
- **Search the web:** a magnifier beside startup items, devices, firewall rules, servers,
  connections, updates and log entries opens a search for it in your browser, on Google, Bing,
  DuckDuckGo or Startpage as chosen in Settings. Nothing is sent until you click it.
- **Notifications:** Windows notifications, switched on per feature in Settings: each update, the
  end of an update run, failed updates, every batch of changes or only failed ones, the firewall
  found off, a new device that can type. By default they stay quiet while WinLevers is the window
  in front. WinLevers runs nothing in the background, so they come only while it is open.
- **Turn off what you do not use:** Settings → Features switches off whole areas, or single
  pages of an area. What is off leaves the left-hand column, Home, shortcuts and the full report,
  and WinLevers reads nothing for it; nothing on the PC changes. Home, History, Settings and About
  always stay on.
- **Settings,** in tabs: General (theme, the left column, tables, search engine), Features (a card per area, its
  pages inside), Security (app lock,
  administrator rights), Notifications, Updates and Storage. The window remembers where it was and how wide you
  dragged the list of pages. Every table shades every second row when that is on.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/settings-features-dark.png" />
  <img src="docs/images/settings-features-light.png" alt="Settings → Features: a card per area, its pages inside" />
</picture>

## How it works

```
 scan                      plan                        apply                     history
 ────                      ────                        ─────                     ───────
 read every lever  ──────▶ preview every write  ──────▶ snapshot, write,  ──────▶ revert a batch
 for every app             old value → new value        read back, journal        or one change
```

1. **Scan.** WinLevers reads the consent store and the GPU preference keys under
   `HKEY_CURRENT_USER`, the same values the Windows Settings app edits, for every app it finds.
2. **Plan.** Your selection becomes a list of registry writes, each with its old and new value.
   Nothing is written until you have seen that list and confirmed it.
3. **Apply.** The values about to change are saved as a JSON snapshot and flushed to disk. Each
   write is then made, read back, and recorded in a SQLite journal with the value it replaced. A
   write that fails its read-back is journaled as failed.
4. **Revert.** From _History_, put back a whole batch or one change. If a value was changed
   outside WinLevers since, the revert says so and leaves it alone.

Two kinds of setting are managed:

- **Privacy permissions:** one lever per capability Windows tracks, each _Allowed_, _Denied_ or
  _Not set_. _Not set_ is a real third state, meaning Windows has no recorded choice; WinLevers
  never collapses it into _Denied_.
- **GPU power preference:** for desktop apps, power saving, high performance, or let Windows
  decide.

The design and the reasoning behind it are in [docs/design.md](docs/design.md) and
[docs/architecture.md](docs/architecture.md).

## Safety

What WinLevers never does:

- Never changes a setting without a preview you have confirmed, and never runs an action
  (an update, an uninstall, a cleanup, a device action, a hosts, DNS or Wi-Fi change, a network
  scan, stopping a Defender scan, deleting something you saved) without asking first, with
  Cancel as the default.
- Never runs as administrator unless you start it that way. A batch that changes a machine-wide
  setting asks for approval once, through the Windows UAC prompt, and a short-lived helper
  shows the list of changes again in its own administrator window, makes only those once you
  approve them there, then exits. Your per-user settings are changed as you, except policies
  (keys under `Policies`), which Windows lets only administrators write: those go through the
  helper, and only when the account that approves is the one that asked. Installing updates
  works the same way: one prompt for the whole list you ticked. So does uninstalling, and the
  helper reads each program's uninstall command from the machine-wide registry itself rather
  than taking it from the app.
- Never runs its administrator helper from a folder anyone but you and administrators can
  change, so nobody can swap a file in it and have it run with administrator rights.
- Never installs an update or uninstalls an app you did not tick, and never restarts the PC.
- Never disables or removes a device Windows needs to start, or one you type, point or click
  with, or the USB controller or Bluetooth radio such a device connects through.
- Never lets a change that would end a Remote Desktop session into the PC go ahead unnamed:
  over Remote Desktop, the preview and the confirmations say which changes would cut it off.
- Never takes ownership of a registry key or changes its permissions.
- Never overwrites a value whose format it doesn't recognise.
- Never reverts a value that was changed outside it after it wrote it.
- Never saves an environment variable that something else changed after you opened it.
- Never stores its own settings in the registry it manages.

Registry access sits behind an interface, and over 1,000 tests run the pipelines and rollback
against an in-memory registry, so all of it is checked without touching a real one.

## Privacy

- **No telemetry, and the network only when you ask.** No analytics, crash reporting or checks
  for WinLevers updates. The Updates page runs winget and Windows Update, which talk to their
  own servers, only when you open it or press Check again or Update. The Connections page sends
  DNS queries only if you turn on host-name lookups, and a search button hands a search to your
  browser only when clicked. The Network scanner and tools send pings, ARP requests, DNS
  lookups and TCP connections only when you press their buttons, the scanner only on the local
  network; DNS **Test speed** sends a few DNS queries to each public resolver it compares.
  System's public address is looked up from api.ipify.org only on its button. Defender's
  signature update is Defender's own download, on its button.
- **What it keeps stays on your computer.** All state is kept in `%LOCALAPPDATA%\WinLevers`:
  - `journal.db`: every batch and write, for rollback.
  - `snapshots/`: the JSON snapshot taken before each batch.
  - `startup-history.json`: when WinLevers first saw each startup item, to point out new ones.
  - `last-checks.json`: when each page last looked, so "new since your last visit" has a date.
  - `held-updates.json`: the updates you held.
  - `update-log.jsonl`: every update WinLevers has run, from which version to which.
  - `uninstall-log.jsonl`: every app WinLevers uninstalled, and what happened.
  - `dns-configurations.json`: the DNS configurations you saved.
  - `hosts-backups/`: the hosts file as it was before each save.
  - `firewall-programs.json`: the programs you made "keep offline" packages for.
  - `profiles/`: the profiles you saved, one `.winlevers` file each.
  - `environment-profiles.json`, `environment-seen.json`: saved environment profiles, and the
    variables as last seen, to show what installers changed.
  - `default-apps-seen.json`: the default apps as last seen, to show resets.
  - `pending/`: plan files handed to the administrator helper, deleted once it is done.
  - `logs/`: diagnostic logs; check the newest if something goes wrong.
  - `settings.json`: theme, window position, the left column's style, table options, shortcuts, the areas turned off,
    notification choices and the app lock's passcode hash.

Details are in [SECURITY.md](SECURITY.md).

## Limits

- **Policy wins.** App levers are under `HKEY_CURRENT_USER`; machine variables, HKLM tweaks,
  services, startup items, scheduled tasks, firewall rules, Bluetooth names, power settings and
  network categories are machine-wide. Policy set by Group Policy or a management tool still wins
  over all of them, firewall rules from Group Policy included.
- **Not everything can be undone from History.** Settings can; actions cannot: installing
  updates, uninstalling apps, cleanup, device actions, the hosts file, DNS and Wi-Fi changes.
  Each says so before it runs.
- **Not every app.** The grid lists desktop apps from the uninstall records, and packaged apps
  once Windows has recorded a permission for them.
- **Snapshots can't be restored from the app yet.** They are there to inspect, or to recover from
  by hand; the journal is what puts changes back.
- **No background-activity lever.** The design's per-app background-activity lever was not
  built; startup items are switched on the Startup pages instead.
- **Updates go as far as winget and Windows Update.** An app winget does not know is not listed,
  and a Store app winget does not list is covered only by asking the Store to update everything.

## Build it yourself

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Visual Studio 2026 (or
compatible) with the **.NET Desktop Development** workload and the **Windows App SDK** component.
The C++ workload is not needed. Then:

1. Clone the repository and open **`WinLevers.sln`**.
2. Right-click **WinLevers.App** and choose **Set as Startup Project**.
3. Set the platform to **x64** (or **ARM64** on Arm).
4. Press **F5**.

Or, without Visual Studio, build and start it from PowerShell in the repository folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\run.ps1             # build Release for this machine and start
powershell -ExecutionPolicy Bypass -File .\run.ps1 -NoBuild    # start the last build
```

To make the same files the Releases page offers (a portable zip and an
[Inno Setup](https://jrsoftware.org/isinfo.php) installer for x64 and ARM64, in
`artifacts/release`):

```powershell
./scripts/Build-Release.ps1                  # needs Inno Setup 6
./scripts/Build-Release.ps1 -SkipInstaller   # the portable zips only
```

The version is `<Version>` in `Directory.Build.props`.

### Screenshots and demo mode

`WinLevers.App.exe --demo` starts the app on made-up data: a PC called DEMO-PC with a dozen apps,
devices, networks, updates and a colleague's profile to review. It reads nothing from this PC
and writes nothing to it; its settings go to a temporary folder, and the startup notice is
skipped because there is nothing to risk. Applying a change there changes only the made-up data.

`WinLevers.App.exe --demo --screenshots <folder>` then opens each page in turn, in the light
theme and the dark, saves what the window shows as PNG files in that folder, and closes. That
is how the pictures in [docs/images](docs/images) are made; run it again after changing a page.

The engine and view models build and test on macOS and Linux too, without the WinUI shell:

```sh
dotnet test WinLevers.Engine.slnx
```

A command-line tool shares the same engine. It is not in the downloads: run it from source. It
uses the same journal as the app, so a batch applied in one can be reverted from the other.

```sh
cd src/WinLevers.Cli
dotnet run -- scan [--all]                                     # read every managed setting; writes nothing
dotnet run -- levers                                           # every lever and its allowed values
dotnet run -- plan  --set <leverId>=<value> --app <substring>  # show what would change; writes nothing
dotnet run -- apply --set <leverId>=<value> --app <substring>  # make the changes, after confirming
dotnet run -- history                                          # past batches
dotnet run -- revert <batchId>                                 # put a batch back
dotnet run -- probe [--key <path>] [--hklm] [--depth n]        # dump raw keys for levers not yet built
```

`--app` matches part of an app's name or key and can be repeated; `--all-apps` targets every app
and has to be asked for by name. `apply` and `revert` ask before writing; `--yes` skips the
question, for scripts, but the full list of writes is always printed first, and every write is
journaled.
**Troubleshooting**

- **Visual Studio shows "unknown project configuration mappings":** close it and delete the
  hidden `.vs/` folder next to the solution.
- **Build fails mentioning `VC\Tools\MSVC`:** `WinLevers.App.csproj` works around this when the
  C++ workload is missing; installing **Desktop development with C++** also fixes it.
- **Machine-wide changes from a working copy:** a Release build refuses to run its administrator
  helper from a folder others can change, such as a network share or a folder Everyone can
  write. Use a Debug build, or install the app, to try those changes.
- **F5 starts the CLI instead of the app:** set **WinLevers.App** as the startup project again;
  Visual Studio stores that choice per user.

## Repository layout

```
src/WinLevers.Core           The lever engine: scan, plan, apply, revert. No platform code.
src/WinLevers.Data           The SQLite journal and the JSON snapshots.
src/WinLevers.Presentation   Every view model, testable without a GUI.
src/WinLevers.Windows        Everything that talks to Windows: registry, services, firewall, power, devices, updates.
src/WinLevers.App            The WinUI 3 shell.
src/WinLevers.Cli            The command-line tool.
tests/                       xUnit tests, against an in-memory registry.
installer/                   The Inno Setup script.
scripts/                     The release build.
docs/                        Design and architecture.
```

## Support

WinLevers is a personal tool, complete for what it was built to do, and provided as is. There is
no support channel, and issues and pull requests are not accepted. It is free to fork: see
[CONTRIBUTING.md](CONTRIBUTING.md) for conventions, a reading order, and how to keep registry
changes safe in your fork.

## Trademarks

Microsoft, Windows, Visual Studio, WinUI and .NET are trademarks of Microsoft Corporation. Every
other name shown in the app, including the app names read from this machine's own records,
belongs to its owner and is used only to identify the software. WinLevers is an independent
project, not affiliated with, sponsored by, endorsed by or supported by Microsoft or any company
whose apps appear in it.

## Licence

[MIT](LICENSE) © 2026 FlosForge (Dimitrios T). The downloads also carry the .NET runtime, the Windows App SDK
and other components, which keep their own licences; see `THIRD_PARTY_NOTICES.txt` beside the app.