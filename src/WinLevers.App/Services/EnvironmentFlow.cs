using Microsoft.UI.Xaml;
using WinLevers.App.Views;
using WinLevers.Core.EnvVars;
using WinLevers.Presentation.EnvVars;

namespace WinLevers.App.Services;

/// <summary>The one route from a variable change to the machine, for both Environment pages.</summary>
/// <remarks>
/// The environment's counterpart of <see cref="PreviewFlow"/>: the diff is
/// shown, the user saves, and both pages are read again so they agree on what
/// is stored now.
/// </remarks>
internal static class EnvironmentFlow
{
    /// <summary>Shows the diff and, if the user saves, saves and refreshes.</summary>
    public static async Task ReviewAndSaveAsync(XamlRoot root, ChangePlan plan)
    {
        var section = App.GetService<EnvironmentViewModel>();

        if (plan.IsEmpty)
        {
            section.Status = "There was nothing to change.";
            return;
        }

        var dialog = new EnvironmentPreviewDialog(new EnvironmentPreviewViewModel(plan)).In(root);
        await dialog.ShowAsync();

        if (dialog.Result is not { } result)
        {
            // Refused because something changed meanwhile: show what is there now.
            if (dialog.Refusal is { } refusal)
            {
                await section.RefreshAsync(refusal);
            }

            return;
        }

        await section.RefreshAsync(EnvironmentViewModel.Describe(result));

        // WinLevers' own edits are not "changed by something else" next time.
        if (result.Batch is { OkCount: > 0 })
        {
            App.GetService<EnvProfilesViewModel>().NoteSaved(plan);
        }

        // Failures are named, as for any batch; a full success needs no dialog.
        if (result.Batch is { FailCount: > 0 } batch)
        {
            await PreviewFlow.ShowOutcomeAsync(root, batch);
        }
    }
}
