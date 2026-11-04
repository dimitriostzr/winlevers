# Changelog

Notable changes, newest first. Each version matches a GitHub release; only the
latest is kept on the Releases page.

## 0.2.1 — 2026-11-04

Guards against locking yourself out of a PC, and a question before every
action that changes something.

- All devices no longer disables or removes a connected keyboard, mouse,
  other input device, USB controller or hub, or the Bluetooth radio.
  Windows keeps a disabled device disabled after a restart, so switching
  off the only keyboard and mouse could leave no way to switch them back
  on. Restart still works on all of them, a remembered one can still be
  cleared, and Device Manager can still do the rest. Turn Bluetooth off
  with its switch in Settings.
- Over Remote Desktop, the preview names every change that would end the
  session: turning off the Remote Desktop service, blocking it in the
  firewall, switching off a Remote Desktop rule, or making a network
  public. Disabling or removing a network adapter, and forgetting the
  Wi-Fi network the PC is on, say the same in their confirmation.
- Every action that changes something now asks first, with Cancel as the
  default. New: restarting or enabling a device, putting back the last DNS
  switch, stopping a Defender scan, scanning a network for the first time
  in a session (only networks you are allowed to scan), deleting a saved
  DNS configuration, environment profile or program package, and an
  import that would replace saved ones of the same name. Settings changes
  already went through the preview, and other actions already asked.

## 0.2.0 — 2026-11-04

WinLevers grows from app permissions into one app for Windows settings:
environment variables, startup items, services, firewall, updates, devices,
tweaks, power and more, every setting previewed, journaled and undoable.

Installing changes: the installer now installs for everyone into Program
Files and asks for administrator rights once, replacing a 0.1.0 installed
for you only. The administrator helper refuses to run from a folder anyone
but you and administrators can change, so a portable copy makes
machine-wide changes only from a folder of your own.

- The administrator helper shows the list of what it is about to do in its
  own window, with Cancel as the default, before it changes anything; a
  program running as you cannot click it. It refuses a plan on a network
  path, checks a policy's owner on the very file it read, and starts
  Windows' tools by their full path.
- Cleanup deletes each file through a handle checked to still be inside the
  folder being cleaned, so a folder swapped for a link during a cleanup
  cannot steer it elsewhere.
- Tweaks: 92 in twelve groups (Explorer, Taskbar, Start and tips, Search,
  Notifications, Privacy, Security, Network, Services, Appearance, System,
  Gaming), up from 21, with ten packages. Services sets 15 background
  services to Disabled through the Service Control Manager and puts
  Windows' own start type back when turned off. A search box finds a tweak
  by its words or its registry value, and the list narrows to one group or
  to what is on or off; only the ticked tweaks shown are applied.
- Notifications: every app that has sent one, with a readable name, when
  it last did, and a switch; applied as one undoable batch.
- A .winlevers file double-clicked while WinLevers is open opens in that
  window rather than a second one.
- The command line's revert puts back every kind of change, not only
  registry values.
- Networks: every network the PC has joined, public or private, changed
  through one administrator prompt and undoable.
- The left column can show icons and labels, a compact version, or icons
  alone; Automatic picks the roomiest that fits the window's height, so the
  column does not scroll on a short screen.
- The version shows in the title bar.
- Tables drawn in one theme are drawn again after switching to the other,
  so no text keeps the old theme's colour.
- Demo mode: `--demo` runs on made-up data and changes nothing on the PC;
  `--demo --screenshots <folder>` takes the README's pictures.
- Profiles: build a set of settings (tweaks on or off, power settings,
  firewall packages, app permissions), keep it, and export it as a
  .winlevers file to send. Opening one, by double-clicking it or from the
  app, shows every setting next to what the PC has, with what it cannot
  apply listed and left alone; the ticked ones go in as one previewed batch
  History can undo. A profile only names settings WinLevers knows, never
  registry paths or commands. The installer opens .winlevers files with
  WinLevers.
- Power: screen and sleep times, hibernate, hard disks, the lid and the
  power and sleep buttons, the critical battery action, USB power saving
  and wake timers, plugged in and on battery, changed through the preview
  and undoable. In the full report too.
- Tweaks and .reg imports that set a policy in your own part of the
  registry (No AutoRun, No web results in Start search, No Recall) no
  longer fail with "Access denied": Windows lets only administrators write
  policies, even your own, so they now go through the administrator prompt.
  The helper writes them only when the account that approves is the one
  that asked, so they never land in someone else's settings. A batch where
  nothing was written now says so instead of offering an undo.
- All devices gains Device Manager's tools: Restart, Disable or Enable, and
  Remove for the selected device, Properties (Windows' own sheet), copying
  its ids and details, Scan for changes, and Clear left-over devices, which
  removes disconnected USB, Bluetooth, storage and display devices Windows
  sets up again by itself. They run through pnputil and one administrator
  prompt; devices Windows needs to start are not offered for disabling or
  removal.
- Settings → Features is a card per area, as Windows' Settings draws them:
  icon, name and what it holds, a switch, and its pages inside when opened.
- The Disk space scanner shows placeholder rows in both of its lists while
  it adds a folder up.
- Lists that take a moment to read (updates, installed apps, startup items,
  firewall rules and packages, USB, Bluetooth and all devices, event logs,
  Defender's detections and log, What changed, restore points) show grey
  placeholder rows in place of the list while they are read, as well as the
  spinner by the title. A read that finishes at once shows none, and the
  rows hold still when Windows' animation effects are off.
- Settings gains Features: turn off the areas you do not use, or single
  pages of an area. What is off leaves the left-hand column, Home, your
  shortcuts and the full report, and WinLevers reads nothing for it; turning
  it on again brings it all back, shortcuts included. Nothing on the PC
  changes either way. Home, History, Settings and About stay on, so a change
  can always be undone and an area always turned back on.
- Renamed FlosForge WinLevers, with a new icon in the FlosForge family style:
  the three levers on a dark plate, the one being set glowing. Install
  folder, data folder and release file names stay WinLevers.
- Search buttons in table rows sit in their own column, centred on the row.
- Updates says what Windows Update found even when nothing is waiting: the
  Windows version and build, the count of waiting and optional updates, when
  Windows last installed updates and whether a restart is pending. A filter
  shows apps or Windows updates on their own.
- Updates gains What changed: Windows Update's own history for the last 45
  days, sorted into Windows, driver, Defender and other updates, and,
  against what WinLevers recorded, what has changed since: settings it set
  that hold something else now (with Put the ticked back, one undoable
  batch), apps it uninstalled that are back, startup items new since the
  last update, and counts of default apps and environment variables that
  changed. Windows does not say what an update changed, so the page puts
  the dates side by side rather than claiming the cause.
- A Tweaks area: well-known changes to how Windows behaves (file
  extensions, the taskbar, suggestions and ads, privacy, long paths, verbose
  status, mouse acceleration and more), each shown on, off or partly on,
  with packages that tick a set at once. Turning them on or off, and Off
  writes Windows' own default back, is one previewed, journaled batch that
  History puts back. Import .reg reads a .reg file, compares every value with
  the PC and applies it the same way; what it cannot apply safely (deleting
  whole keys, multi-string values, other hives) is listed, not skipped
  silently.
- Apps gains Default apps: which app opens every everyday file type and
  link (and every type you chose), with Change… opening Windows' own chooser,
  since Windows 11 blocks programs writing these; defaults reset since you
  last looked, by an update or an installer, are shown.
- Environment gains Changes and profiles: what installers changed in your
  variables and PATH since you last looked, entry by entry, with Put back;
  and named profiles to save, load (adding and changing, or exactly),
  export and import. WinLevers' own edits never show as someone else's.
- Defender: a full scan asks first and says what it costs; a scan still
  running in Defender's service (it outlives the window that started it, as
  one started from WinLevers did here, keeping 9 of 12 cores busy) shows as
  a banner with Stop, whoever started it.
- Devices gains All devices: every device, grouped and searchable, with
  problems in Device Manager's words, and each device's driver, location,
  dates and hardware ids.
- Defender, Firewall and Privacy have distinct icons; Defender's headline is
  tinted green, orange or red, and Update intelligence sits beside the
  intelligence it updates instead of among the scans.
- Hosts marks entries that name an address instead of a name: they block
  nothing, and the count says so.
- Storage, a new area: Space adds up any folder with the largest files under
  it; Cleanup measures and empties temporary files, caches, crash dumps,
  error reports and Windows Update downloads.
- Network gains DNS (switch adapters between well-known providers or your
  own saved configurations, test their speed, put back, import and export),
  Hosts (an editor with packages, block list import and backups) and Wi-Fi
  (saved networks, their passwords, forgetting them).
- History gains Restore points: list them and make one.
- Installed apps flags apps others depend on: essential ones (runtimes,
  drivers, VM tools, the Store, App Installer, Windows Security) are locked
  until allowed, and take-care ones (Visual C++ and .NET runtimes, SDKs,
  security software) say why and are named again before uninstalling.
- Microsoft Defender, a new area: protection status, quick, full and custom
  scans, intelligence updates, the detection history with counts by
  category, severity and week, and Defender's event log in words.
- The Add shortcut menu lists every page, pinned ones ticked, instead of
  hiding pinned pages; the Network tools inputs are full height again.
- Network, a new area. Scanner finds every device on the local network by
  ping and ARP, with its MAC address, name, ping time, open ports and a guess
  at what it is, and opens its web page or looks up its maker. Tools pings,
  traces a route, looks up a name and checks a port.
- System and Home show the last minute of processor, memory and network use
  as live charts, sampled every second only while one of them is open, with a
  crosshair that reads every series. System adds a space meter per drive.
- System information, a new area: the computer, Windows, processor, memory,
  graphics, drives, disks, each network adapter's addresses and the battery,
  with search, copy, export and a public address lookup made only on request.
  The full report starts with it.
- Installed apps, a new area: every desktop program and Store app with its
  version, install date and size; search, filter, sort; tick several and
  uninstall them in one go, quietly where the installer allows, behind one
  administrator prompt for programs installed for every user. Removed lists
  every result, including folders left behind.
- Every table with tick boxes has one in its header: ticked when every row
  shown is, a dash when some are; it replaces the Tick all and Select all
  buttons and never ticks rows the filters hide or held updates.
- Scheduled tasks have their own area in the left column.
- Home shortcuts: pin any page to Home and get to it in one click.
- Remote access and the Firewall overview show a green tick for a server that
  is not running or is blocked.
- Connections: choose how often it samples, from every second to every 30.
- Search buttons in details panels stay clear of the scrollbar, and highlight
  on hover.
- Event logs, a new area: read Windows' logs by log, level, time range, event
  id and source, search what was read, see counts by level, a chart over time
  and the top sources and events, open any event in full, export it, search
  its event id. Highlights read unexpected shutdowns, blue screens, crashes,
  service failures, disk problems, update failures, restarts, failed sign-ins
  and the week's errors.
- History now has tabs: Journal, every write across all batches to search and
  filter, and App log, WinLevers' own diagnostic log.
- Settings in tabs: General, Security, Notifications, Updates, Storage.
- Home shows remote access (SSH, Remote Desktop, file sharing and more).
- Every table shades every second row when the setting is on, leaves room for
  the scrollbar, and centres its cells; search buttons look like buttons.
- run.ps1 builds Release by default, which makes resizing the window
  noticeably smoother than the Debug build it used to start.
- Firewall Overview: whether SSH, Remote Desktop, file sharing, WinRM, Telnet,
  FTP, VNC, web servers, databases or the Docker API listen, and whether the
  firewall lets other devices reach them and from where; who can reach the
  internet; programs online now; devices connected now; every listener with
  the rule that decides it.
- Firewall Connections: a live monitor of every TCP connection, sampled every
  two seconds while open, with a recording of closed ones, filters, export,
  host-name lookup on request and one-click "keep this program offline".
- App lock: passcode (salted hash), Lock button and Ctrl+L, lock after a
  chosen time without input, lock at start.
- Search buttons beside details across the app, using the engine chosen in
  Settings.
- Home redesigned: a summary sentence, tiles, a "Needs attention" list from
  every area, and a timeline of recent updates and changes.
- Home, the new first area: what is running now, pending updates and how many
  are major, the last update and the past week's, the firewall's state, recent
  changes and Bluetooth batteries, with a way into each page and the full
  report. The per-app area's dashboard is now its "Overview".
- Areas with a few pages (Environment, Startup, Firewall, Devices, Updates)
  show them as tabs above the page; Privacy & permissions keeps its column of
  levers, which can now be dragged wider or narrower and remembers its width.
- Notifications, switched on per feature in Settings: each update, the end of
  a run, failed updates, batches of changes or only failed ones, the firewall
  found off, and a new device that can type.
- Updating no longer leaves apps open that their installers started: what an
  installer started is closed again unless it was open before the update.

- Startup auditor, a new Startup area: Run keys and Startup folders, scheduled
  tasks, services and shell extensions, each with what it runs, its file's
  signature and signer, who registered it and when. WinLevers records when it
  first saw each item and points out what appeared or went since the last
  visit. Ticked items can be switched off and back on through the preview,
  and undone from History; nothing is deleted. The preview and History now
  describe startup switches in words ("On → Off").
- Firewall, a new area. Rules: every Windows Firewall rule with its
  direction, action, program, ports and networks; tick rules to switch them
  off or on through the preview, undone from History. Packages: named sets
  of block rules applied and removed together (SMB to the internet, LLMNR
  and NetBIOS name lookups, inbound Remote Desktop, file sharing on public
  networks, script hosts), and "Keep a program offline" for any program.
  Removing a package takes out only the rules it added.
- USB device history, in a new Devices area: every USB device this PC has
  set up, grouped into gadgets, with its roles, first, last and removal
  dates and drivers. A device that can type and is new since your last
  visit, or that is a keyboard and a drive at once, is flagged. Read-only.
- Bluetooth, in the Devices area: every paired device with its battery,
  paired and last-connected dates, services and drivers. Rename goes through
  the preview and is undone from History; Forget removes the pairing after a
  warning that it cannot be undone. The audio codec is not shown because
  Windows does not expose it.
- Updates, a new area: desktop and Store apps from winget and everything
  Windows Update offers, in one list with installed and available versions.
  Tick what to update and WinLevers installs it one at a time behind a
  single administrator prompt, apps first and Windows last, with each result
  on its row; it can also ask the Microsoft Store to update all its apps.
  Stop after the update under way, hold updates you do not want offered.
  Updates are not journaled: they cannot be undone. A new major version is
  shown in red and a minor one in orange. While updates run, waiting rows
  are orange and the one being updated is blue with the step it is at. The
  Log page records every update: when, from which version to which, the
  result, the message and how long it took.
- Reports everywhere: the Privacy advisor, Variables, PATH, the Startup pages
  the Firewall pages, USB history, Bluetooth and Updates each have an Export menu (CSV of what the page lists, or a
  Markdown report), and the Dashboard has a Full report of every area in one
  Markdown file.
- A three-column window: the areas of the app on the left (Privacy &
  permissions, Environment, and History, Settings and About at the bottom),
  the open area's pages in the middle, and the page on the right. The app
  still opens on the dashboard. The window background is now solid rather
  than tinted by the desktop wallpaper.

- Environment variables and PATH, from FlosForge EnvPath, in a new Environment
  group in the sidebar:
  - **Variables:** your user variables, the machine's, the ones Windows sets at
    sign-in, and the combined set a new program gets. Create, edit, rename and
    delete user and machine variables, with a list editor for PATH and other
    semicolon lists, and %VARIABLE% expansion shown as you type.
  - **PATH:** a health check for folders that no longer exist, duplicates,
    programs hidden by an earlier folder, unexpanded %VARIABLES%, empty or
    malformed entries and length, with fixes you tick and review together.
  - Every save shows a diff first, is journaled, and can be undone from
    History. A variable that something else changed after you opened it is not
    overwritten. Running programs are told the environment changed.
- Machine-wide changes. A batch that changes a machine-wide setting asks for
  administrator approval once, and a short-lived copy of the app makes only
  those changes, from a plan file whose hash it checks, then exits. The app
  itself still never runs elevated, and still journals and snapshots every
  change in your own profile.
- Scheduled tasks and services can be changed and put back like any registry
  value: a task's enabled state through Task Scheduler, a service's start type
  through the Service Control Manager.
- Journals and snapshots from 0.1.0 read unchanged.

## 0.1.0 — preview

First public release. Everything in it is a per-user (`HKCU`) setting.

- Privacy permission lenses: one per capability Windows lists under
  *App permissions*, with allow / deny / not set per app.
- GPU preference lever for desktop apps: power saving or high performance.
- Select any set of apps, set several levers at once, preview the exact
  writes, apply as one batch.
- Journal of every write with the value it replaced; revert a change or a
  batch from *History*; a revert that finds a value changed since reports it.
- Snapshot of the values each batch will write, saved as JSON and flushed
  before the first write.
- Profiles: capture the current settings and apply them again later.
- Dashboard with counts per lever, and CSV export of every table.
- Privacy advisor: the permissions that matter most, who holds each, and a
  deny for the allowed apps or for the ones with no setting.
- A privacy bar on the dashboard and the advisor, and a bar per lever tile.
- Sort the grid by any column from its header.
- Remembers window placement, theme and table options.

Also in this release:

- A risk notice on every launch, before the app can be used. It recommends a
  full System Restore point, with a button that opens the Windows System
  Protection page, states that the app comes with no warranty and no support,
  and requires a ticked checkbox to continue. Anything else — Exit, Esc, or a
  notice that could not be shown — closes the app.
- A *Trademarks and affiliation* notice on the About page, in the README and
  in the launch notice: not affiliated with, endorsed by or supported by
  Microsoft or by any company whose apps appear in the grid; Microsoft,
  Windows, Visual Studio, WinUI and .NET are Microsoft's trademarks, and every
  other name shown — including the app names, which are read from this
  machine's own records — belongs to its owner and is used only to identify
  the software.
- README leads with a *Use at your own risk* section covering the restore
  point and the no-warranty terms.
- About and Settings lay their cards out in two columns on a window wide
  enough for them, and stack them when it is not. Both pages used to pin a
  720px column to the left edge, which left two thirds of the default 1500px
  window empty. About also carries its own *Use at your own risk* card, so the
  terms are readable after the launch notice has been dismissed.
- Released under the MIT licence. The About page shows the copyright line
  and links to the licence.
- Unmaintained. The project is provided as is, for anyone to fork.
- Docs: an [architecture](docs/architecture.md) page with the project
  dependency graph and the apply and revert pipelines as diagrams, a note in
  the design on where the code has moved away from it, and a contributing
  file written for forks.
- No support channel, by decision. Issues and pull requests are off, and the
  About page no longer offers *Report a problem*. The licence is the offer:
  take the code and use it.
- Corrected claims in the README, About and Settings pages. The grid lists
  desktop apps from the uninstall records and packaged apps once Windows has
  recorded a permission for them, not every installed app. A snapshot is
  written before every batch but cannot be restored from the app yet. A
  revert shows a value changed since and leaves it alone; there is no
  per-item choice. "Every write is reversible" became "every change that
  lands can be put back": a write that fails its read-back is journaled as
  failed and left out of a revert.
- README reordered to lead with what the app is for and is not, then a quick
  start. Build quirks moved under Troubleshooting, the support policy is
  stated once, and the note on how it was made sits at the end.

Downloads: a per-user installer and a portable zip for x64 and ARM64,
self-contained, on the Releases page, with the third-party licences beside
the exe. Or build it from source, as the README explains.

Known limits: the background-activity and startup levers described in the
design are not in this release, and nothing writes machine-wide under `HKLM`.
