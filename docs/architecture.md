# WinLevers — architecture

**As built, September 2026, version 0.1.0; updated for version 0.2.1,
November 2026, which added machine-wide changes and the areas beyond app
permissions.** This is the current-state
reference. It says what the pieces are, how a change travels from a checkbox
to the registry and back out, and which rules the tests pin. It does not say
why the app is shaped this way; that is the [design](design.md), a historical
record whose *Decisions* section is the place to start when something here
looks odd. Where the two disagree, this page is right. How to build and run
the app is in the [README](../README.md).

The diagrams are Mermaid. GitHub renders them; a plain editor shows the
source, which reads well enough on its own.

## The shape of it

Six projects. The line that matters runs between the two that can only be
built on Windows and the four that build and test anywhere.

```mermaid
flowchart TD
    subgraph windows ["Windows only, net10.0-windows"]
        App["WinLevers.App<br/>WinUI 3 shell: XAML and wiring"]
        Cli["WinLevers.Cli<br/>console front end over the same engine"]
        Win["WinLevers.Windows<br/>the real registry, Task Scheduler and services"]
    end
    subgraph anywhere ["Builds and tests anywhere, net10.0"]
        Pres["WinLevers.Presentation<br/>view models, scanning, filtering, apply orchestration"]
        Data["WinLevers.Data<br/>SQLite journal, JSON snapshots, administrator helper"]
        Core["WinLevers.Core<br/>levers, plans, executor, IRegistry, ISettingStore"]
    end
    App --> Pres
    App --> Win
    Cli --> Pres
    Cli --> Win
    Pres --> Data
    Data --> Core
    Win --> Core
```

The shell and the CLI also reference Core and Data directly; the diagram
shows the layering, not every edge. Each test project references exactly one
source project.

| Project | Holds |
|---|---|
| `WinLevers.Core` | `AppIdentity` and the inventory scan, `ILever` and its two implementations, `BatchPlanner`, `BatchExecutor`, `OpRunner`, `RevertPlanner`, `SettingAddress` and `MachineSettings`, and the `IRegistry`, `ISettingStore`, `IScheduledTaskStore`, `IServiceStore`, `IElevatedRunner`, `IApplyJournal` and `ISnapshotStore` seams. Uses only the base class library. |
| `WinLevers.Data` | `SqliteApplyJournal` over EF Core, `JsonSnapshotStore`, and the administrator helper: `ElevatedPlanFile`, `ElevatedHelper`, `ElevatedProcessRunner`. |
| `WinLevers.Presentation` | `MachineScan`, every view model, filters, profiles, the privacy catalogue, CSV export, `CommandLine` parsing, `UiSettings`. Depends on CommunityToolkit.Mvvm, which is platform-neutral. |
| `WinLevers.Windows` | `WindowsRegistry`, `WindowsScheduledTasks` (Task Scheduler COM), `WindowsServices` (Service Control Manager). |
| `WinLevers.App` | `Program`, which is also the administrator helper; views, the composition root, the preview dialog, the diagnostic log. No logic that could live one layer down. |
| `WinLevers.Cli` | `scan`, `levers`, `plan`, `apply`, `probe`, `history`, `revert`. |

The rule behind the split: XAML cannot be compiled off Windows, and the engine
is where every edge case lives. So the engine never names the real registry,
and the view models live in Presentation rather than in the shell, where
nobody could test them.

## Five abstractions

Almost everything is built from these.

**`IRegistry`** is the seam. Four reads, two writes, and one contract: every
access failure surfaces as `RegistryAccessDeniedException`, so a scan across
hundreds of keys owned by other applications marks one row unreadable rather
than dying. `InMemoryRegistry` is the test double; `WindowsRegistry` is the
real one and opens both hives through the 64-bit view explicitly, so the
Uninstall scan can address `WOW6432Node` by path as a source of its own.

**`ILever`** is one managed setting. It is constructed over a registry, reads
an app's state, and plans a change without writing. There are two
implementations. `ConsentStoreLever` is instantiated once per capability the
machine actually has under `ConsentStore`, so a capability added by a Windows
update is readable and writable before it has a display name.
`GpuPreferenceLever` manages `UserGpuPreferences`, where the value *name* is
the executable path. Nothing about paths is shared between the two.

**`ISettingStore`** is what the apply pipeline reads and writes through.
A `SettingAddress` names one setting as a store and two strings: a registry
value (`CurrentUser` or `LocalMachine`, key, value name), a scheduled task's
enabled state (`ScheduledTask`, task path, `Enabled`) or a service's start
type (`Service`, service name, `StartType`). Every state travels as a
`RegistryValue`: a task as a DWORD 1 or 0, a service as one of the
`ServiceStartTypes` strings. `MachineSettings` routes each address to
`IRegistry`, `IScheduledTaskStore` or `IServiceStore`. Every failure surfaces
as `SettingAccessException`, of which `RegistryAccessDeniedException` is one.
A task is never deleted and a service is never stopped: those are not cleanly
revertible, and only the enabled state and the start type are.

**`LeverState`** is what a lever reports for an app.

| Kind | Meaning |
|---|---|
| `NotApplicable` | The lever does not exist for this app. Shown as such, never as unset. |
| `NotSet` | No recorded preference. Windows decides. |
| `Set` | An explicit value, in the lever's own wire format. |
| `Mixed` | The app's executables disagree. |
| `Unrecognised` | The key holds a shape the lever cannot parse. Reported, never written into. |

An app with several executables aggregates: `Unrecognised` wins over
everything, any disagreement is `Mixed`, otherwise the common value.

**`WriteOp`** is one change to one setting, shaped so it can become one journal row.
It carries the old and the new value, and `null` on either side means
*absent*: an absent old value is journaled as null, and a null new value is a
delete. `NotSet` is not `Deny`, and collapsing them would make a revert grant
nothing back while looking like a success. A lever that fans out across four
executables produces four ops with four old values.

## Scanning

`MachineScan.Read` is the one place the shell reads the registry. It builds
the lever set from the capabilities the machine has, scans the inventory, and
reads every lever for every app once. The result is a snapshot: the grid never
touches the registry on scroll, and staleness is answered by *Rescan machine*,
not by polling.

The inventory is unioned from three registry sources. The Uninstall keys under
`HKLM`, `HKLM\WOW6432Node` and `HKCU` supply display names, publishers and
install locations. `ConsentStore` sub-key names supply the package family
names and executable paths that already hold a grant. `UserGpuPreferences`
value names supply executables that hold a GPU preference. `InventoryMerge`
attaches each executable to an Uninstall entry: one that names it outright
wins, otherwise the entry whose install location contains it, most specific
first, otherwise the executable stands alone as its own row.

The `PackageManager` source the design lists is not used, because it needs
WinRT and cannot live in Core. So packaged apps appear under their family
names, and only once they hold a grant.

## The apply pipeline

Five stages, and the middle three are where the app earns trust. The plan is
pure, the preview is the only gate, and the executor snapshots and journals
around every write.

```mermaid
sequenceDiagram
    actor User
    participant Shell as Shell<br/>bulk edit, lens button, profile
    participant Preview as PreviewDialog
    participant Apply as ApplyService
    participant Exec as BatchExecutor
    participant Snap as ISnapshotStore
    participant Journal as IApplyJournal
    participant Reg as IRegistry

    Shell->>Reg: read, via each ILever.Plan
    Note over Shell: BatchPlanner builds the BatchPlan. Reads only.
    Shell->>Preview: BatchPlan: ops, rejections, counts
    Preview-->>User: "128 changes across 35 apps, 12 skipped"
    User->>Preview: Apply
    Preview->>Apply: Apply(plan)
    Apply->>Exec: Execute(plan)
    Exec->>Reg: read every value the plan will write
    Exec->>Snap: Save(snapshot), flushed to disk
    Exec->>Journal: BeginBatch
    loop each WriteOp, in plan order
        Exec->>Reg: re-read the value now
        Exec->>Reg: SetValue, or DeleteValue when NewValue is null
        Exec->>Reg: read back and compare
        Exec->>Journal: RecordChange, Applied or Failed
    end
    Exec->>Journal: CompleteBatch
    Exec-->>Preview: BatchResult
    Preview-->>User: outcome, every failure named
```

1. **Plan.** `BatchPlanner` takes the selection and the levers the user moved
   and asks each lever for a `LeverPlan`. Ops for a value already at target,
   for a lever that does not apply, or for a key of unrecognised shape come
   back as rejections rather than being dropped, because the preview has to
   count them. Planning reads and never writes, so a plan can be built,
   shown and thrown away.
2. **Preview.** In the shell, `PreviewFlow` is the one route from a plan to
   the registry. Bulk edit, the lens buttons on the selection bar, the
   privacy advisor and a saved profile all end there, and `PreviewDialog` is
   the only place an Apply button exists. The CLI prints the same plan on the
   console and asks before writing; `--yes` answers for scripts.
3. **Snapshot.** `BatchExecutor` reads every value the plan will touch and
   hands them to `ISnapshotStore`, which writes JSON and flushes it to disk
   before returning. The snapshot is scoped to that batch's writes. An empty
   plan takes no snapshot and opens no batch.
4. **Execute.** Ops run sequentially in plan order. Each one re-reads the
   value immediately before writing, so the journal records what was actually
   replaced rather than what the scan saw. A null new value deletes. After
   writing, the value is read back and compared; a key that accepted the
   write and kept its old content is a failure, not a success. Every op is
   journaled as it lands, committed row by row, so a crash mid-batch leaves a
   journal that describes the writes that already happened. A failure never
   stops the ops after it.
5. **Report.** The batch is closed with its counts, and the shell lists every
   failure with its cause.

### Machine-wide changes

The app never runs elevated. An op whose scope is `Machine` is not made in
the app's process unless that process was started elevated; otherwise the
executor runs the user-scope ops first, then hands every machine-scope op of
the batch to `IElevatedRunner` in one call, so the user sees one UAC prompt
per batch.

`ElevatedProcessRunner` writes the ops to a plan file under `pending\`,
starts the app's own exe with `--elevated-apply <plan> <sha256>` through the
`runas` verb, with System32 as its working folder, and waits. In the
elevated copy, `Program` sets its working folder to System32 and hands
straight to `ElevatedHelper` before any window exists. The helper, with the
Windows checks the app supplies in `HelperChecks` (`HelperSecurity` in the
App project):

- refuses a plan path that is not on a local drive;
- refuses to run if the app's own folder can be changed by anyone but SYSTEM,
  Administrators, TrustedInstaller and the approving account (a Release build
  only: the installer puts the app in Program Files);
- holds the plan open, sharing reads only, hashes the bytes it read and
  refuses a plan that does not match;
- refuses the whole plan if any op is user-scope, or addresses `HKCU` other
  than a policy key (`Software\Policies`, `...\CurrentVersion\Policies`),
  because in that process `HKCU` belongs to whoever answered the prompt; a
  policy is written only if the open plan's owner is the helper's own
  account;
- shows the list of changes in a message box of the elevated process, Cancel
  by default, and stops unless it is approved there;
- runs each op through `OpRunner`, the same re-read, write, read-back the
  executor uses, and appends each outcome to an outcomes file, flushed as it
  lands, before exiting.

The outcomes file is created new, never appended to, and the plan folder must
not be a link. The update helper (`--elevated-update`) makes the same folder,
path and approval checks before it runs updates, uninstalls and tool jobs.

Back in the app, each outcome becomes a journal row like any other. Ops the
helper never reported on, because the prompt was declined or the helper
stopped, are journaled as failed, which is what a revert then leaves alone.
The snapshot is taken by the app before the helper starts. The one gap: the
helper's changes reach the journal when the helper finishes, not as each one
lands, so if the app itself dies while the helper runs, the outcomes file in
`pending\` is the only record of them.

`ApplyService` in Presentation wraps the executor, the journal and the revert
planner so the shell holds no apply logic of its own. It is synchronous by
design and the shell runs it off the UI thread.

### Environment variables

The Environment pages, ported from FlosForge EnvPath, live in
`WinLevers.Core.EnvVars` (model, expansion, the PATH health check and its fix
planner) and `WinLevers.Presentation.EnvVars` (the pages and the editor).
They are not levers: they edit variables, not per-app settings. But a saved
change travels the same pipeline as any batch. `EnvironmentReader` reads
`HKCU\Environment` and the machine's `Session Manager\Environment` through
`IRegistry`, without expanding them, and `EnvironmentPlanner` turns a set of
variable changes into ordinary `WriteOp`s, one per variable, or two for a
rename (the new name written before the old one is deleted). So every save is
snapshotted, journaled under the lever id `environment.variable`, and undone
from History.

Two flags exist for them, and levers leave both off:

- `WriteOp.RequireUnchanged` makes `OpRunner` refuse a write when the setting
  no longer holds the op's old value. A permission read at scan time is still
  the user's to set; a PATH an installer extended meanwhile is not the user's
  to overwrite. The flag travels in the plan file, so the helper checks it too.
  `EnvironmentService` also checks every variable before planning and refuses
  the whole save up front, so a stale edit never reaches the UAC prompt.
- `BatchPlan.MachineFirst` runs the machine-scope ops first and the user-scope
  ops only if every one of them landed; otherwise the user ops are journaled
  as failed. Moving a PATH entry between the user and machine PATH is a
  removal from one and an addition to the other, and a declined prompt must
  leave both as they were.

After any batch, apply or revert, that changed a variable, `ApplyService`
sends `WM_SETTINGCHANGE` for "Environment" through `IEnvironmentBroadcast`,
so Explorer hands the new values to programs started afterwards.

### Tweaks

`TweakCatalog` in `WinLevers.Core.Tweaks` lists each tweak as registry
values with an On value and an Off value (null deletes, which is how most of
Windows' defaults are restored). `TweakPlanner.StateOf` reads them through
`ISettingStore`, and `Plan` turns ticked tweaks into a `BatchPlan` of
`WriteOp`s with lever id `tweak.{id}`, writing only what differs, so the
batch goes through preview, journal, elevation for HKLM values and History
like any other. `RegFile.Parse` reads regedit's format (strings with
escapes, dword, hex and hex(1/2/3/4/b), `=-` deletes, `@`, continuation
lines) into `RegEntry` values; `PlanImport` plans them under `tweak.import`.
What the pipeline cannot represent or revert one value at a time, `[-key]`,
hex(7) and hives other than HKCU and HKLM, is returned as skipped lines with
a reason, never applied.

### Startup items

`StartupInventory` in `WinLevers.Core.Startup` reads Run and RunOnce keys,
the Startup folders (`IStartupFolders`), scheduled tasks (`ITaskInventory`,
Task Scheduler's COM API), services and shell extensions (context menu
handlers, icon overlays, `ShellServiceObjectDelayLoad`). It only reads. Each
`StartupItem` carries a `StartupSwitch`: the one setting that turns it off the
way Windows' own tools do, and the values for off and on.

| Kind | Switch | Scope |
|---|---|---|
| Run entry, Startup folder file | `Explorer\StartupApproved\Run`, `Run32` or `StartupFolder`, the twelve bytes Task Manager writes | User for `HKCU`, Machine for `HKLM` |
| Scheduled task | The task's enabled flag | Machine |
| Service | Its start type: Disabled to switch off, Manual to switch on | Machine |
| Shell extension | Its CLSID in `Shell Extensions\Blocked` | Machine |
| RunOnce entry | None: it runs once and removes itself | — |

`StartupPlanner` turns ticked items into ordinary `WriteOp`s under lever ids
`startup.*`, so a switch is previewed, journaled and undone like any lever.
`IFileInspector` (WinVerifyTrust against the embedded signature or the system
catalog, no revocation check, so no network) supplies the signer;
`StartupItem.IsMicrosoft` trusts only a verified signature. WinLevers' own
`StartupHistory`, saved by `JsonStartupHistoryStore`, records when each item
was first seen, so items that appear or go between visits are pointed out.

### Firewall

`IFirewallStore` (`WindowsFirewall`, late-bound over `HNetCfg.FwPolicy2`)
reads every rule without administrator rights and changes two kinds of
setting. `SettingStore.FirewallRuleEnabled` switches any rule on or off. The
API gives rules no id and names repeat, so a rule is addressed by
`FirewallRules.Key`, a hash of its raw fields (resource strings unresolved,
so the key does not change with the display language); rules alike in every
field do the same thing and are switched together.
`SettingStore.FirewallOwnRule` is a rule WinLevers adds, addressed by name:
its value is the rule's definition as JSON, and null removes it.
`MachineSettings` refuses it for any name not starting with
`FirewallRules.NamePrefix`, so no write and no revert can remove a rule
WinLevers did not make. The definition is stored at the end of the rule's
description and read back from there, because Windows rewrites some fields
as it stores them (`10.0.0.0/8` comes back as `10.0.0.0/255.0.0.0`) and the
read-back after a write has to see exactly what was written.

`FirewallPackages` holds the shipped packages, all block rules, and plans
apply, remove and switch as ordinary `BatchPlan`s at machine scope, so they go
through the preview, the administrator helper and the journal like any other
change. A user's "keep it offline" packages are kept as the programs they are
for (`JsonBlockedProgramStore`) and rebuilt with `FirewallPackages.BlockProgram`.

### Network

`INetworkReader` (`WindowsNetworkReader`) reads the TCP and UDP tables with
GetExtendedTcpTable and GetExtendedUdpTable, owner process ids included, the
way `netstat -ano` does, and names each process with QueryFullProcessImageName
and, for svchost and the like, the services inside it from the Service Control
Manager; names are cached for half a minute. No administrator rights.
`Exposure` turns a snapshot into listeners (one per protocol, port and
program; UDP replies on the dynamic range left out) and judges each against
the firewall rules for the networks this PC is on now: a matching enabled
inbound block rule wins, else a matching allow rule (its remote addresses say
who), else the profile's default. Rules for a Store app's sandbox
(`IsForAppPackage`: a package id, an owning user, or a package resource name)
and rules with a limit only the registry holds (`HiddenLimit`, Wi-Fi Direct's
`TTK2_27` keyword) are left out, because they do not apply to desktop
programs. `ExposureViewModel` is the Overview page; `ConnectionsViewModel`
samples every two seconds while its page is shown and keeps one row per
connection, with closed ones kept greyed while asked to; `IHostNames`
(`DnsHostNames`) looks names up only when the user turns it on.

### System information

`ISystemInfoReader` (`WindowsSystemInfo`) returns a `SystemReport` of titled
`InfoSection`s of label/value `InfoItem`s, and a problem line for any part it
could not read rather than failing the whole read. WMI queries name their
properties (`SELECT … FROM`): asking for every property of Win32_Processor
makes WMI compute live load figures and takes seconds. Memory, power and
firmware type come from kernel32, network adapters from
System.Net.NetworkInformation, and language names from `GetLocaleInfoEx`
because the app runs with invariant globalization. `InfoFormat` turns raw
numbers into the page's words. `IPublicAddress` (`IpifyPublicAddress`) is the
one network request and runs only from its button. `SystemInfoViewModel`
reads once when first shown, picks the highlights and filters by search;
`MasonryLayout` packs the cards into columns by height.

`ISystemLoad` (`WindowsSystemLoad`) samples processor time (GetSystemTimes),
memory (GlobalMemoryStatusEx) and the adapters' byte counters, each measured
since the previous sample. `LiveLoad` keeps the last 60 samples as
`ChartData` for `LineChart`; MainWindow ticks it once a second only while
System or Home is shown. Chart colours are the first two categorical slots
(blue, orange), checked for colour-vision separation and contrast on both
card surfaces.

### Event logs

`ILogReader` (`WindowsEventLogs`, over System.Diagnostics.Eventing.Reader)
lists every log and reads a `LogQuery`: its `XPath` is the structured filter
Windows applies while reading (levels, with 0 riding along with Information;
time range; event ids; providers), each log is read newest first and stops at
the maximum, and messages are formatted only for kept events. An unreadable
log, such as Security without administrator rights, becomes a problem line,
not a failed read. `LogStats` counts by level, ranks sources and events and
slices time into equal buckets for the chart (`BarChart`, one series, a tooltip
per bar). `LogPreset.Highlights` are the ready-made reads. `LogsViewModel`
searches what was read without reading again.

### Small tools

Storage, DNS, Hosts, Wi-Fi and Restore points share one way to act as an
administrator: their jobs ride the update pipeline as `UpdateJobKind.Cleanup`,
`Dns`, `Hosts`, `RestorePoint` and `Wifi`, with `UpdateJob.Payload` for what
the job carries, and `AdminJob.Refusal` checks each before the helper runs it.
A cleanup is a key in `CleanupCatalog`, whose path templates are compiled in;
a DNS change is an interface index and addresses that parse (`DnsServers`),
applied with netsh; a hosts file must read as one (`AdminJob.HostsProblem`,
tolerant of the trailing dots and odd names real files carry); restore point
and Wi-Fi jobs carry plain text only. Answers that are data, such as the
restore point list or a Wi-Fi key, come back in the outcome message.
`HostsFile` keeps every line it does not understand verbatim, so a save
changes only what the user changed; packages sit between marker comments.
Wi-Fi uses the WLAN API rather than netsh, whose output is translated.

### Defender

`IDefender` (`WindowsDefender`) reads MSFT_MpComputerStatus, MSFT_MpThreat
and MSFT_MpThreatDetection from root\Microsoft\Windows\Defender (none needs
administrator rights; exclusions do, and are not read), and the
Microsoft-Windows-Windows Defender/Operational log. Scans and intelligence
updates run MpCmdRun, which a standard user may start; stopping a scan asks
MpCmdRun -Scan -Cancel so the service stops too, not just the front end.
`DefenderViewModel` serves the three pages; the per-week chart counts events
1006/1116 from the log, which outlives a cleared detection history.

### Local network

`ILanScanner` and `INetTools` (`WindowsLanScanner`). `LanNetwork` is an
adapter's IPv4 address and prefix; a subnet wider than /22 is scanned as the
/24 around this PC. Each address gets a ping and a `SendARP` at once, up to
128 in parallel; SendARP blocks for about three seconds on an empty address,
so it runs on its own thread rather than starving the pool. A device found by
either then gets a reverse DNS lookup and TCP connects to `LanPorts.Probed`,
from which `LanPorts.Guess` names its likely kind. A MAC with the locally
administered bit set is a private one and has no maker to look up.
`ScannerViewModel` inserts devices in address order as they arrive; reports
go through `UiProgress`, which posts to the UI thread in order. The scanner is
left out of the full report on purpose: building a report never sends traffic.

### Devices

`IDeviceInventory` lists device nodes on given buses; `WindowsDeviceInventory`
asks SetupAPI without DIGCF_PRESENT, so unplugged devices come back too, each
with Windows' own first-install, last-arrival and last-removal dates. No
administrator rights are needed and nothing is written. `UsbHistory` groups
the nodes by container id into the gadgets a person plugged in, names each
from the product string it reports, and flags a keyboard that first appeared
after the previous visit (`ILastCheckStore`) and a gadget that is a keyboard
and a drive or network adapter at once.

`BluetoothDevices` groups the nodes on the BTHENUM, BTHLE and BTHLEDEVICE
buses the same way, keeping groups that have a device node with an address;
the PC's own radio has none and is left out. The inventory adds the battery
level (`{104EA319-6EE2-4701-BD47-8DDBF425BBE5},2`, undocumented) and the
Bluetooth stack's last-connected time (`{2BD67D8B-8BEB-48D5-87E0-6CDA3428040A},11`).
A rename is an ordinary `WriteOp` at `SettingStore.BluetoothName`, Machine
scope with `RequireUnchanged`, so it goes through the preview, the
administrator helper and the journal like any other change.
`WindowsBluetoothNames` reads the name from the stack's per-device key and
writes it with `BluetoothUpdateDeviceRecord`. Forgetting is deliberately not a
setting: `IBluetoothPairing` (`WindowsBluetoothPairing`, WinRT `UnpairAsync`)
is called directly by the page, one device at a time, and never journaled,
because no write can put a pairing back.

### Installed apps

`IProgramInventory` (`WindowsProgramInventory`) lists desktop programs with
`ProgramScan`, which reads the three Uninstall roots by the rules Settings
follows (a name and a way to remove it; not a system component, a child entry
or an update), and the user's packages from `PackageManager`, leaving out
frameworks and resource packs and marking System-signed ones as parts of
Windows. Each app has a `ProgramKey`: `desktop:HKLM64|HKLM32|HKCU:<key>` or
`store:<full name>`. `UninstallPlan.For` picks the quietest removal the
registration allows: msiexec /x by product code, the registered quiet command,
an Inno Setup uninstaller with its silent switches, else the registered
command, which opens a window.

Removals reuse the update pipeline as `UpdateJobKind.Uninstall` jobs whose id
is the program key. `ProgramsViewModel` runs Store apps and per-user programs
in-process first, then machine-wide programs through `ElevatedUpdateRunner`
in one prompt. `UpdateRun.Refusal` lets the helper take only HKLM keys, and
`ProgramUninstaller` reads the entry afresh from the registry, so the helper
runs nothing the job file names and nothing a standard user could have
written. After a non-MSI uninstaller exits, the entry's disappearance is the
answer (many hand over to a copy of themselves and exit at once); a folder
left behind is named in the outcome. Results go to `uninstall-log.jsonl`,
read by `RemovedAppsViewModel`. `SelectAllCheckBox` is the header tick box on
every table with row ticks: it reads and writes the rows' own property by name.

### Updates

Not settings, so not `WriteOp`s and not journaled: nothing can reliably put
an old version back. `IAppUpdateFinder` (`WingetCli`) runs
`winget upgrade` and `Winget.ParseUpgrades` reads its table, since winget has
no machine-readable output for upgrades: column starts come from the header's
words, kept where nine rows in ten have a space before them, and a row that
does not line up is read from the right. `IWindowsUpdateFinder`
(`WindowsUpdateAgent`) searches the Windows Update Agent API late-bound
through IDispatch; searching needs no administrator rights.

A run is a list of `UpdateJob`s, ordered by `UpdateRun.Order`: winget
packages, then the Store request, then Windows updates, which are the ones
that want a restart. `UpdateRun.Execute` carries them out one at a time,
reporting each start and end and checking for a stop before each, the same
way in either process. Without administrator rights `ElevatedUpdateRunner`
writes the jobs to `pending\updates-<id>.json`, starts the app's own exe with
`--elevated-update <jobs> <sha256>` through `runas`, and polls the outcomes
file every half second for progress; "Stop after this one" creates a stop
file, which the helper only looks for. `ElevatedUpdateHelper` checks the hash
and refuses the whole list if any job fails `UpdateRun.Refusal`: a winget id
must look like one (so nothing can pass as an argument), the source must be
winget or msstore, and a Windows Update id must be a GUID. In the helper,
`WindowsUpdateExecutor` runs winget per package (`--id --exact --silent`,
agreements accepted, no interactivity), downloads and installs through the
Windows Update Agent, and asks the Store to update everything through the MDM
bridge's `MDM_EnterpriseModernAppManagement_AppManagement01.UpdateScanMethod`,
the call Intune makes. An app started elevated uses `LocalUpdateInstaller`
instead. Holds are keys in `held-updates.json` (`JsonUpdateHoldStore`).

With its output captured winget prints no progress bar, only a line as each
step starts, so `WingetCli` reads its output line by line and
`Winget.PhaseOf` turns the step lines into phases ("Downloading…",
"Installing…"); `WindowsUpdateAgent` reports its own before searching,
downloading and installing. `UpdateRun` passes each new phase on as a
`Running` outcome, which the helper writes to its outcomes file like any
other. The page shows a row orange while it waits and blue while it runs.
`UpdatesViewModel` appends an `UpdateLogEntry` to `IUpdateLog`
(`JsonlUpdateLog`, `update-log.jsonl`) as each result lands, from progress
or the final list, whichever comes first, with the versions from the row it
was planned from. `VersionGaps.Of` compares the leading numbers of the
dot-separated parts to call a gap major, minor or patch.

With `UpdateJob.CloseLaunchedApps`, `WingetCli` notes the programs running
before the upgrade and `ProcessWatch` polls the process list while winget
runs, adding every process started since by winget or one of its
descendants (`LaunchedProcesses.Grow`). Polling while it runs matters: an
installer that starts the app and exits leaves the app's parent id naming a
process that is gone. Three seconds after winget exits, survivors other than
winget's own plumbing whose program was not running before are asked to
close, and ended if they have no window or ignore it. Start times are
compared throughout, because process ids are reused.

What changed (`UpdateDecoderViewModel`) reads Windows Update's history
through `IUpdateHistory` (`WindowsUpdateHistory`, IUpdateSearcher.QueryHistory,
no administrator rights) and sorts titles with `UpdateClassifier`. The rest is
`UpdateDecoder` in Core, against WinLevers' own records: `Drift` takes each
setting's last journaled write, keeps those from applied batches not since
undone (environment variables excepted: their page tells an installer's edit
from a lost one) and reports those whose value differs now; `PutBack` plans
them as ordinary `WriteOp`s. `Returned` matches the uninstall log against the
program inventory by name, and `NewStartup` reads the Startup page's history
without saving it, so nothing is marked as seen. Default apps and environment
counts come from refreshing those pages' view models.

## Revert

A revert is not a special execution path. It is planned by re-reading the
machine, turned into an ordinary batch and run through the same executor,
which is what makes a revert itself revertible.

```mermaid
flowchart TD
    first(["Each recorded change of the batch, last first"]) --> applied{"Was it applied?"}
    applied -- "no, it failed" --> never["Skip: never applied"]
    applied -- yes --> reread["Re-read the value now"]
    reread -- "access denied" --> drift1["Skip: drifted, unreadable"]
    reread -- readable --> same{"Still the value<br/>the change wrote?"}
    same -- no --> drift2["Skip: drifted<br/>expected and actual shown"]
    same -- yes --> restore["Restore op<br/>NewValue = what the change replaced"]
    never --> rplan["RevertPlan: ops and skips"]
    drift1 --> rplan
    drift2 --> rplan
    restore --> rplan
    rplan --> run["BatchExecutor, kind Revert<br/>snapshot, journal, report"]
    run --> mark["Journal links the original batch<br/>to the revert that undid it"]
```

Changes are unwound last-first, so two writes to one value restore correctly.
A change that never applied replaced nothing and is left alone. A value that
is no longer what the change wrote has been changed by something else since,
and the revert leaves it alone; `RevertSkip` carries the expected and actual
values so the shell can show both. There is no per-item override. Null on both sides is a match: a
deletion has been left alone if the value is still absent. The restore op
sets the new value to what the original change replaced, and null there
deletes rather than writing a default.

## Reports

A page that can be exported implements `IReportable`: a title, a file-name
slug, the one `ReportTable` its CSV holds (what it lists, as filtered) and the
tables its Markdown report holds. `Report` writes the Markdown, with the same
header on every report (machine, time, and a line saying what the file
contains and that it was written nowhere else). `FullReport` builds one
document from the same view models the pages show, reading any area not yet
opened first; Startup there leaves out what a verified Microsoft signature
covers and says how much. The shell's `ExportButton` and `ReportExport` save
through the same file picker as every other export.

## What is on disk

Everything lives under `%LOCALAPPDATA%\WinLevers`. Nothing of the app's own
goes into the registry it edits.

| File | Written by | Holds |
|---|---|---|
| `journal.db` | `SqliteApplyJournal` | `Batches` and `Changes`. One change row per registry write, committed as it is made. A batch's `RevertedBy` points at the batch that undid it. Values are stored with their registry kind so a `REG_EXPAND_SZ` never comes back as a `REG_SZ`. |
| `snapshots\<batchId>.json` | `JsonSnapshotStore` | The values a batch was about to write, as they stood, flushed before the first write. Kept apart from the journal so the two do not share a point of failure. The store can load one back; no restore path is built yet. |
| `pending\plan-<id>.json` | `ElevatedProcessRunner` | The machine-scope ops of a batch, for the administrator helper, beside its `.outcomes.jsonl` answer. Deleted when the helper is done; a leftover cannot be applied without approving UAC again. |
| `pending\updates-<id>.json` | `ElevatedUpdateRunner` | The update jobs for the administrator helper, beside its `.outcomes.jsonl` answer and, when asked, a `.stop` file. Deleted when the helper is done. |
| `held-updates.json` | `JsonUpdateHoldStore` | The updates the user held, by kind and id. |
| `settings.json` → `Lock` | `UiSettingsStore` | The app lock: a salted PBKDF2 hash of the passcode, its salt and rounds, the auto-lock minutes. Never the passcode. |
| `update-log.jsonl` | `JsonlUpdateLog` | One line per update WinLevers ran: when, from and to which version, the result, the message and how long it took. Appended, never rewritten. |
| `firewall-programs.json` | `JsonBlockedProgramStore` | The programs the user made "keep it offline" packages for. The rules live in the firewall; losing this file loses only the page's entries. |
| `logs\winlevers-<date>.log` | `AppDiagnostics` | What the application did: unhandled exceptions and faults. Never what is on the machine. This is where to look when something went wrong. |
| `settings.json` | `UiSettingsStore` | Theme, table options, window placement. |
| `last-checks.json` | `JsonLastCheckStore` | When each page that reports "new since your last visit" last looked. |
| `startup-history.json` | `JsonStartupHistoryStore` | Every startup item present at the last check, with when WinLevers first saw it. Read leniently and rewritten whole; losing it loses only the "new" marks. |
| profile files | `Profile` | Wherever the user saves them. Every explicit setting on the machine, keyed so a desktop app can be found again by executable name rather than by a path that exists on one machine only. |

## The shell

`AppHost` is the composition root and the only place `WindowsRegistry` is
named. Every view model takes `IRegistry`, which is what lets all of them be
tested against the in-memory fake. One journal is opened for the life of the
process.

Views are XAML with code-behind that binds and forwards; the state they show
is on view models in Presentation. `ShellViewModel` holds the one scan every
lens is computed from and the one row list every filter narrows. Selection
lives on the rows, so it survives switching lens and changing filters, which
is the workflow the app exists for.

The window has three columns. The left-most lists the areas of the app
(`SectionViewModel`): Home first, then Privacy & permissions, Environment and
the rest, and History, Settings and About, which belong to the whole app, at
the bottom. The middle column lists the open area's pages, the lenses whose
`Section` matches, and only Privacy & permissions uses it, with a page per
lever; a `SplitterHandle` beside it drags its width, saved in settings. Areas
with a few pages (`SectionViewModel.UsesTabs`) show them in a `SelectorBar`
above the page instead, and an area with one page shows neither. The right
column is the page. A page opened from another page, such as a dashboard tile that
opens a lever, brings its area with it, and each area remembers the page last
open in it. The window has no system backdrop: a solid base rather than Mica,
which tinted the grey controls with the wallpaper.

History has three tabs. `JournalViewModel` lists `SqliteApplyJournal.Entries`,
the latest writes across all batches by row id with their batch's kind and
whether it was undone; `AppLogViewModel` parses the diagnostic log files
(`AppLog.Parse`: a timestamped line starts an entry, the rest continue it).

Tables shade alternate rows through `RowShading`, an attached property that
paints each row's content as its container is filled. The row template's
presenter in the Windows App SDK draws only hover, pressed and selected
backplates, never the item's Background, so the row's padding is moved into
its content once and the content carries the shade edge to edge.

`HomeViewModel` summarises other view models rather than reading anything of
its own, so Home and the pages cannot disagree, and follows `UpdatesViewModel`
live. It builds the tiles, the "needs attention" list and the activity
timeline from them each time Home is shown.

`AppLock` keeps a salted PBKDF2-SHA256 hash of the passcode in settings and
covers the window with `LockView` while locked, taking the page out of the
tree's reach; input anywhere postpones the automatic lock, which a timer
checks every ten seconds. The start-up notice waits for the unlock, because
a dialog would show above the lock screen. `SearchWebButton` opens
`WebSearch.For` in the default browser with the engine chosen in Settings. Notifications go through `AppNotifier`, which reads
`NotificationSettings` at each event and stays quiet while the window is in
front if asked to; `WindowsNotifications` shows them with the Windows App
SDK's `AppNotificationManager`, registered when the app starts. Batches reach
it through `ApplyService.BatchFinished`, updates from `UpdatesViewModel`, the
firewall and USB alerts from their pages.

Every unhandled exception is logged and, where possible, swallowed rather
than allowed to kill the window: a process that writes to other
applications' keys must not vanish mid-batch without a trace.

The CLI is the same engine without a window. `scan`, `levers`, `plan` and
`probe` write nothing; `apply` and `revert` go through the same executor and
journal as the shell.

## Invariants the tests pin

The engine has tests for every rule it enforces. The ones that matter most:

- No write happens without a plan the user has seen. In the shell, only the
  preview dialog applies one. In the CLI, `apply` and `revert` print the plan
  and ask, unless `--yes` was passed.
- The snapshot is flushed to disk before the first registry write.
- One journal row per registry write, committed as it is made.
- Every write re-reads before and reads back after, and a read-back mismatch
  is a failure.
- Absent is `null`, in the journal, the snapshot and the op. Reverting to
  *not set* deletes; it never writes a default.
- A revert never writes over a value that has drifted, and never undoes a
  change that failed.
- A lever never writes into a key whose current shape it cannot parse.
- The app never runs elevated. Machine-scope ops run in the administrator
  helper, behind one UAC prompt per batch, unless the app was started elevated.
- The helper applies only a plan whose hash matches the one approved, and
  refuses the whole plan if any op is user-scope or addresses `HKCU`.
- A scheduled task is only ever enabled or disabled, and a service only ever
  has its start type changed. Neither is deleted or stopped.
- The app never takes ownership of a key or rewrites an ACL.

Counts as of October 2026, all xunit, all against the in-memory registry,
task and service fakes:

| Suite | Tests |
|---|---|
| `WinLevers.Core.Tests` | 257 |
| `WinLevers.Presentation.Tests` | 195 |
| `WinLevers.Data.Tests` | 43 |

`WindowsRegistry`, `WindowsScheduledTasks` and `WindowsServices` have no
automated tests. It is exercised by hand on a
Windows machine, and any test written for it must confine itself to a sandbox
key such as `HKCU\Software\WinLevers\TestHive`.

## Where to look

- A new lever: implement `ILever` in Core, add it to `LeverSet`, and write a
  test per state transition. `GpuPreferenceLever` is the smaller example.
- A new capability: one line in `CapabilityCatalog`, and one in
  `PrivacyCatalog` if it deserves a card on the advisor.
- The exact registry locations: `ConsentStorePath`, `GpuPreferenceLever`,
  `UninstallScan`, and the lever catalogue in the [design](design.md).
- What the preview counts mean: the remarks on `BatchPreview` and
  `LeverPlan`.
- Why a value is stored the way it is: `RegistryValueCodec` and the DTOs in
  `JsonSnapshotStore`.
