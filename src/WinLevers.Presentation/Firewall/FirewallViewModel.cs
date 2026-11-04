using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Firewall;
using WinLevers.Core.Settings;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Firewall;

/// <summary>The Firewall area: every rule, switched on and off, and packages of rules applied together.</summary>
/// <remarks>
/// Both pages read the same scan. Every change is an ordinary batch:
/// previewed, made by the administrator helper, journaled, and undone from
/// History. Packages only ever add block rules and only ever remove rules
/// they added.
/// </remarks>
public sealed partial class FirewallViewModel : ObservableObject, IReportable
{
    private readonly IFirewallStore _firewall;
    private readonly IBlockedProgramStore _programs;
    private readonly Notifications.AppNotifier _notifier;
    private FirewallProfiles? _warnedOff;
    private List<FirewallRuleRow> _all = [];
    private Dictionary<string, string> _own = new(StringComparer.Ordinal);
    private bool _loaded;

    /// <summary>Creates the area.</summary>
    public FirewallViewModel(IFirewallStore firewall, IBlockedProgramStore programs, Notifications.AppNotifier? notifier = null)
    {
        _firewall = firewall;
        _programs = programs;
        _notifier = notifier ?? Notifications.AppNotifier.None;
    }

    /// <summary>The rules the filters let through.</summary>
    public ObservableCollection<FirewallRuleRow> Rows { get; } = [];

    /// <summary>Every rule from the last read, for the Overview's verdicts.</summary>
    public IReadOnlyList<FirewallRule> AllRules => [.. _all.Select(r => r.Rule)];

    /// <summary>The firewall's state from the last read.</summary>
    public FirewallState State { get; private set; } = new(FirewallProfiles.All, FirewallProfiles.None);

    /// <summary>The packages: WinLevers' own, then the user's.</summary>
    public ObservableCollection<FirewallPackageRow> Packages { get; } = [];

    /// <summary>Narrows the rules to names, groups and programs that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>0 both directions, 1 inbound, 2 outbound.</summary>
    [ObservableProperty]
    public partial int DirectionFilter { get; set; }

    /// <summary>Whether rules Windows and Store apps put there are left out.</summary>
    [ObservableProperty]
    public partial bool HideBuiltIn { get; set; } = true;

    /// <summary>Whether only blocking rules are listed.</summary>
    [ObservableProperty]
    public partial bool OnlyBlocking { get; set; }

    /// <summary>Whether only rules that are off are listed.</summary>
    [ObservableProperty]
    public partial bool OnlyOff { get; set; }

    /// <summary>Whether a read is under way.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>What the list holds.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>The firewall's own state, in words.</summary>
    [ObservableProperty]
    public partial string StateText { get; set; } = string.Empty;

    /// <summary>Whether the firewall is off for any kind of network.</summary>
    [ObservableProperty]
    public partial bool IsPartlyOff { get; set; }

    /// <summary>Why the firewall could not be read, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string Problem { get; set; } = string.Empty;

    /// <summary>Whether the firewall could not be read.</summary>
    public bool HasProblem => Problem.Length > 0;

    /// <inheritdoc/>
    public string ReportTitle => "Windows Firewall";

    /// <inheritdoc/>
    public string ReportSlug => "firewall";

    /// <summary>Reads the first time either page is opened.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Reads every rule and the packages' state again.</summary>
    public async Task RefreshAsync()
    {
        IsBusy = true;

        try
        {
            var scan = await Task.Run(_firewall.Scan);

            _all = [.. scan.Rules.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).Select(r => new FirewallRuleRow(r))];
            _own = scan.Rules
                .Where(r => r.IsWinLevers)
                .GroupBy(r => r.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => FirewallRules.DefinitionIn(RawDescription(g.First())) ?? string.Empty, StringComparer.Ordinal);

            Problem = scan.Problem ?? string.Empty;
            State = scan.State;
            Describe(scan.State);
            _loaded = true;

            ApplyFilter();
            RebuildPackages();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The batch that switches the ticked rules on or off.</summary>
    public BatchPlan PlanSwitch(bool on) => FirewallPackages.PlanSwitch(Rows.Where(r => r.IsTicked).Select(r => r.Rule), on);

    /// <summary>The batch that adds what a package is missing.</summary>
    public BatchPlan PlanApply(FirewallPackageRow row) => FirewallPackages.PlanApply(row.Package, Current);

    /// <summary>The batch that applies a package, for a profile.</summary>
    public BatchPlan PlanApply(FirewallPackage package) => FirewallPackages.PlanApply(package, Current);

    /// <summary>How much of a package is in place, from the last read.</summary>
    public PackageState StateOf(FirewallPackage package) => FirewallPackages.StateOf(package, Current);

    /// <summary>The batch that removes a package's rules.</summary>
    public BatchPlan PlanRemove(FirewallPackageRow row) => FirewallPackages.PlanRemove(row.Package, Current);

    /// <summary>Adds a "keep it offline" package for a program and returns it.</summary>
    /// <exception cref="ArgumentException">The path is not a full path to an .exe.</exception>
    public FirewallPackageRow AddProgram(string path, bool inbound)
    {
        var program = new BlockedProgram(path.Trim(), inbound);
        var package = program.ToPackage();
        var list = _programs.Load().Where(p => p.ToPackage().Id != package.Id).Append(program).ToList();

        _programs.Save(list);
        RebuildPackages();

        return Packages.Single(p => p.Package.Id == package.Id);
    }

    /// <summary>Forgets a user package. Only when none of its rules are in the firewall, so no rule is left behind unlisted.</summary>
    public bool DeleteProgram(FirewallPackageRow row)
    {
        if (row.Package.IsBuiltIn || row.State != PackageState.NotApplied)
        {
            return false;
        }

        _programs.Save([.. _programs.Load().Where(p => p.ToPackage().Id != row.Package.Id)]);
        RebuildPackages();
        return true;
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Firewall rules",
        HideBuiltIn
            ? "Rules added by programs, by you and by WinLevers. Rules Windows and Store apps put there are left out."
            : "Every rule in Windows Firewall.",
        ["Rule", "Group", "Direction", "Action", "State", "Networks", "Program or service", "Protocol and ports", "Remote addresses"],
        [
            .. Rows.Select(r => (IReadOnlyList<string>)
            [
                r.Name, r.Rule.Group, r.DirectionText, r.ActionText, r.StateLabel, r.ProfilesText, r.ProgramText, r.PortsText, r.Rule.RemoteAddresses,
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        new("Firewall", null, ["Setting", "Value"], [["State", StateText], ["Rules", _all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)]]),
        CsvTable(),
        new(
            "Packages",
            "Named sets of block rules, applied and removed together.",
            ["Package", "Made by", "State", "Rules"],
            [.. Packages.Select(p => (IReadOnlyList<string>)[p.Package.Name, p.Package.IsBuiltIn ? "WinLevers" : "You", p.StateText, p.Package.Rules.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)])]),
    ];

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnDirectionFilterChanged(int value) => ApplyFilter();

    partial void OnHideBuiltInChanged(bool value) => ApplyFilter();

    partial void OnOnlyBlockingChanged(bool value) => ApplyFilter();

    partial void OnOnlyOffChanged(bool value) => ApplyFilter();

    // The description as Windows holds it: the definition sits at its end,
    // after the sentence, and resolving resource strings leaves it alone.
    private static string RawDescription(FirewallRule rule) => rule.Description;

    private string? Current(string name) => _own.TryGetValue(name, out var definition) ? definition : null;

    private void Describe(FirewallState state)
    {
        var off = FirewallProfiles.All & ~state.On;

        IsPartlyOff = off != FirewallProfiles.None;

        // Once per change of what is off, not at every read.
        if (IsPartlyOff && _warnedOff != off)
        {
            _notifier.Notify(Notifications.NotifyTopic.FirewallOff, "Windows Firewall is off",
                $"Off for {FirewallRules.ProfilesText(off)} networks. Turn it back on in Windows Security.");
        }

        _warnedOff = IsPartlyOff ? off : null;
        StateText = (off == FirewallProfiles.None
                ? "Windows Firewall is on for every kind of network"
                : state.On == FirewallProfiles.None
                    ? "Windows Firewall is off"
                    : $"Windows Firewall is off for {FirewallRules.ProfilesText(off)} networks")
            + (state.Current == FirewallProfiles.None ? "." : $". This PC is on a {FirewallRules.ProfilesText(state.Current)} network.");
    }

    private void ApplyFilter()
    {
        var text = Search.Trim();

        Rows.Clear();

        foreach (var row in _all)
        {
            var rule = row.Rule;

            if ((HideBuiltIn && rule.IsBuiltIn)
                || (DirectionFilter == 1 && rule.Direction != FirewallDirection.In)
                || (DirectionFilter == 2 && rule.Direction != FirewallDirection.Out)
                || (OnlyBlocking && rule.Action != FirewallAction.Block)
                || (OnlyOff && rule.Enabled))
            {
                continue;
            }

            if (text.Length == 0
                || rule.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || rule.Group.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || rule.Program.Contains(text, StringComparison.OrdinalIgnoreCase)
                || rule.Service.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                Rows.Add(row);
            }
        }

        var hidden = HideBuiltIn ? _all.Count(r => r.Rule.IsBuiltIn) : 0;
        Status = (Rows.Count == 1 ? "1 rule" : $"{Rows.Count} rules")
            + (hidden > 0 ? $" · {hidden} built into Windows hidden" : string.Empty);
    }

    private void RebuildPackages()
    {
        Packages.Clear();

        foreach (var package in FirewallPackages.BuiltIn.Concat(_programs.Load().Select(p => p.ToPackage())))
        {
            Packages.Add(new FirewallPackageRow(package, FirewallPackages.StateOf(package, Current)));
        }
    }
}

/// <summary>One rule as a row.</summary>
public sealed partial class FirewallRuleRow(FirewallRule rule) : ObservableObject
{
    /// <summary>The rule.</summary>
    public FirewallRule Rule { get; } = rule;

    /// <summary>Whether it is ticked for a switch.</summary>
    [ObservableProperty]
    public partial bool IsTicked { get; set; }

    /// <summary>Its name.</summary>
    public string Name => Rule.Name;

    /// <summary>What to search the web for: the rule and its program.</summary>
    public string SearchQuery => Rule.Program.Length > 0 ? $"{Rule.Name} {Path.GetFileName(Rule.Program)} firewall" : $"{Rule.Name} firewall rule";

    /// <summary>Its group, or who added it.</summary>
    public string GroupText => Rule.IsWinLevers ? "Added by WinLevers" : Rule.Group;

    /// <summary>"In" or "Out".</summary>
    public string DirectionText => Rule.Direction == FirewallDirection.In ? "In" : "Out";

    /// <summary>"Allow" or "Block".</summary>
    public string ActionText => Rule.Action == FirewallAction.Allow ? "Allow" : "Block";

    /// <summary>How the action is drawn.</summary>
    public StateTone ActionTone => Rule.Action == FirewallAction.Allow ? StateTone.Positive : StateTone.Negative;

    /// <summary>"On" or "Off".</summary>
    public string StateLabel => Rule.Enabled ? "On" : "Off";

    /// <summary>How the state is drawn.</summary>
    public StateTone StateTone => Rule.Enabled ? StateTone.Neutral : StateTone.Muted;

    /// <summary>The networks it applies to.</summary>
    public string ProfilesText => FirewallRules.ProfilesText(Rule.Profiles);

    /// <summary>The program, the service, or "Any program".</summary>
    public string ProgramText => Rule.Program.Length > 0 ? Rule.Program
        : Rule.Service.Length > 0 ? $"Service {Rule.Service}"
        : "Any program";

    /// <summary>Protocol and the ports that matter for its direction.</summary>
    public string PortsText => FirewallRules.ProtocolText(Rule.Protocol,
        Rule.Direction == FirewallDirection.In ? Rule.LocalPorts : Rule.RemotePorts);

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => Name;
}

/// <summary>One package as a card.</summary>
public sealed class FirewallPackageRow(FirewallPackage package, PackageState state)
{
    /// <summary>The package.</summary>
    public FirewallPackage Package { get; } = package;

    /// <summary>How much of it is in place.</summary>
    public PackageState State { get; } = state;

    /// <summary>The state in words.</summary>
    public string StateText => State switch
    {
        PackageState.Applied => "Applied",
        PackageState.Partly => "Partly applied",
        _ => "Not applied",
    };

    /// <summary>How the state is drawn.</summary>
    public StateTone StateTone => State switch
    {
        PackageState.Applied => StateTone.Positive,
        PackageState.Partly => StateTone.Caution,
        _ => StateTone.Muted,
    };

    /// <summary>Whether Apply has anything to do.</summary>
    public bool CanApply => State != PackageState.Applied;

    /// <summary>Whether Remove has anything to do.</summary>
    public bool CanRemove => State != PackageState.NotApplied;

    /// <summary>Whether it can be deleted from the list: the user's, and not in the firewall.</summary>
    public bool CanDelete => !Package.IsBuiltIn && State == PackageState.NotApplied;

    /// <summary>Who made it.</summary>
    public string MadeBy => Package.IsBuiltIn ? "From WinLevers" : "Made by you";

    /// <summary>The rules it adds, one line each.</summary>
    public IReadOnlyList<string> RuleLines =>
    [
        .. Package.Rules.Select(r =>
            $"Block {(r.Direction == FirewallDirection.In ? "in" : "out")} · {FirewallRules.ProtocolText(r.Protocol, r.Direction == FirewallDirection.In ? r.LocalPorts : r.RemotePorts)}"
            + (r.Program is { Length: > 0 } program ? $" · {program}" : string.Empty)
            + (r.RemoteAddresses is { Length: > 0 } ? " · internet addresses only" : string.Empty)
            + (r.Profiles != FirewallProfiles.All ? $" · {FirewallRules.ProfilesText(r.Profiles)} networks" : string.Empty)),
    ];

    /// <summary>Used by screen readers to name the card.</summary>
    public override string ToString() => Package.Name;
}
