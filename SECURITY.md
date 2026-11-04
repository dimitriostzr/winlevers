# Security

WinLevers has no security reporting channel; it is published as source for
anyone to take.

That is safe to say because of what the app is. It has no telemetry and no
update channel, and goes on the network only when the user presses a button
that says so (update checks through winget and Windows Update, the network
scanner and tools, the DNS speed test, host-name lookups, the public address
lookup). It changes only the machine it runs on, as the user running it,
after showing every change, and journals every setting it writes.
Machine-wide changes and updates go through one administrator prompt and a
helper that shows the list again in its own administrator window before it
acts, and that refuses to run from a folder anyone but the approving account
and administrators can change. The worst it can do is confined to that
machine.
The journal is what puts a change back; the snapshot taken before each batch
is there to inspect, or to recover from by hand.

If you find a way for it to write something the preview did not show, to
skip the snapshot or the journal, to revert over a value changed outside it
without saying so, to make a machine-wide change without the administrator
prompt, or to get the administrator helper to do anything other than the
changes in the plan the user approved, or the update helper to run anything
but the winget packages, Windows updates and Store request the user ticked,
or any uninstall command other than the one an installer registered under
HKLM for a program the user ticked, or a cleanup outside the fixed list of
categories or outside its folders, a hosts file that is not one, DNS servers
that are not addresses, a Wi-Fi job other than showing or forgetting one
saved network, a restore point other than listing them or making one with a
plain description, or a device action other than enabling, disabling,
restarting or removing one device by its instance id, or scanning for
hardware changes, or to act without the approval in its own window,
that is a real defect. If you fork it, the fix belongs there, and the tests in
`WinLevers.Core.Tests` are where to pin it so it stays fixed.

Dependencies are pinned in `Directory.Packages.props`, and the build fails
on a NuGet audit warning, so a published advisory shows up the next time you
build.
