namespace WinLevers.Core.EnvVars.Analysis.Rules;

/// <param name="Soft">
/// Older Windows components and programs handle only this many characters of PATH
/// (the registry-to-environment code had a 2048-character buffer).
/// </param>
/// <param name="Hard">Documented PATH limit on Windows 7 and later; above it PATH can be truncated or dropped.</param>
/// <param name="ApproachRatio">Start mentioning the length at this fraction of <paramref name="Soft"/>.</param>
public sealed record LengthLimits(int Soft = 2047, int Hard = 4095, double ApproachRatio = 0.9)
{
    /// <summary>The limits Windows actually has.</summary>
    public static LengthLimits Default { get; } = new();
}

/// <summary>Warns as the expanded PATH approaches the lengths at which Windows silently truncates it.</summary>
public sealed class LengthRule(LengthLimits limits) : IPathRule
{
    /// <inheritdoc/>
    public IEnumerable<Finding> Evaluate(PathContext context)
    {
        var effective = context.Expanded.EffectivePath.Length;
        var machine = context.Expanded.MachinePath.Length;
        var savings = SavingsFromOtherFixes(context);
        var tip = savings > 0
            ? $" Fixing the duplicate and missing entries above would save about {savings} characters."
            : "";

        if (effective > limits.Hard)
        {
            yield return Create(
                Severity.Error,
                $"PATH is too long: {effective:N0} characters",
                $"Past {limits.Hard:N0} characters Windows can cut PATH off or ignore it, and programs stop being " +
                $"found in confusing ways.{tip}");
        }
        else if (machine > limits.Soft)
        {
            yield return Create(
                Severity.Warning,
                $"The machine PATH is over {limits.Soft:N0} characters",
                $"It's {machine:N0} characters long. Parts of Windows and some older programs only read the first " +
                $"{limits.Soft:N0} and silently drop the rest.{tip}");
        }
        else if (effective > limits.Soft)
        {
            yield return Create(
                Severity.Warning,
                $"PATH is over {limits.Soft:N0} characters",
                $"It's {effective:N0} characters long. Parts of Windows and some older programs only read the first " +
                $"{limits.Soft:N0} and silently drop the rest.{tip}");
        }
        else if (effective > limits.Soft * limits.ApproachRatio)
        {
            yield return Create(
                Severity.Info,
                $"PATH is getting long: {effective:N0} of {limits.Soft:N0} characters",
                $"There's still room, but tidying up now avoids trouble later.{tip}");
        }
    }

    private static Finding Create(Severity severity, string title, string explanation) =>
        new(RuleIds.Length, severity, title, explanation, []);

    private static int SavingsFromOtherFixes(PathContext context) =>
        context.FindingsSoFar
            .Where(f => f.RuleId is RuleIds.Duplicate or RuleIds.Dead)
            .SelectMany(f => f.Fix?.Edits.OfType<RemoveEntry>() ?? [])
            .Distinct()
            .Select(r => context.Find(r.Scope, r.ScopeIndex))
            .Sum(e => e is null ? 0 : e.Expanded.Length + 1);
}
