using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Apply;

/// <summary>Makes one change: re-read, write, read back.</summary>
/// <remarks>
/// Shared by the executor and the administrator helper, so a change made with
/// elevation is checked exactly like one made without.
/// </remarks>
public static class OpRunner
{
    /// <summary>Makes one change and reports what happened. Never throws for a refused setting.</summary>
    public static OpOutcome Run(ISettingStore store, WriteOp op)
    {
        RegistryValue? replaced;

        try
        {
            // Re-read immediately before writing. The plan's OldValue was read
            // at scan time, and what the journal must record is the value this
            // write actually replaced.
            replaced = store.Read(op.Address);
        }
        catch (SettingAccessException exception)
        {
            return new OpOutcome(ChangeStatus.Failed, null, exception.Message);
        }

        if (op.RequireUnchanged && replaced != op.OldValue)
        {
            return new OpOutcome(ChangeStatus.Failed, replaced,
                "Something else changed this after the change was prepared, so it was not overwritten.");
        }

        try
        {
            // A null new value is "no recorded preference", which is the absence
            // of a value and not a value. Writing a default back would grant
            // nothing while looking like a success.
            store.Write(op.Address, op.NewValue);
        }
        catch (SettingAccessException exception)
        {
            return new OpOutcome(ChangeStatus.Failed, replaced, exception.Message);
        }

        try
        {
            var actual = store.Read(op.Address);

            // A key can accept a write and keep its old content — an ACL that
            // permits opening but not setting, or policy that rewrites it back.
            // Trusting the write would journal a change that never happened and
            // leave the user with a revert that undoes nothing.
            if (actual != op.NewValue)
            {
                return new OpOutcome(ChangeStatus.Failed, replaced,
                    $"Wrote the value but read back {Describe(actual)}.");
            }
        }
        catch (SettingAccessException exception)
        {
            return new OpOutcome(ChangeStatus.Failed, replaced,
                $"Wrote the value but could not read it back: {exception.Message}");
        }

        return new OpOutcome(ChangeStatus.Applied, replaced, null);
    }

    private static string Describe(RegistryValue? value) =>
        value is null ? "nothing" : $"\"{value.AsString() ?? value.Kind.ToString()}\"";
}
