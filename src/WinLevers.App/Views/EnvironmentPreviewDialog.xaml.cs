using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.EnvVars;

namespace WinLevers.App.Views;

/// <summary>The gate for variable changes: the diff, then Save. Nothing is written before Save.</summary>
public sealed partial class EnvironmentPreviewDialog : ContentDialog
{
    /// <summary>Creates the dialog over a plan that has written nothing.</summary>
    public EnvironmentPreviewDialog(EnvironmentPreviewViewModel preview)
    {
        Preview = preview;

        InitializeComponent();

        IsPrimaryButtonEnabled = !preview.Plan.IsEmpty;
        PrimaryButtonClick += OnSave;
    }

    /// <summary>What the dialog shows.</summary>
    public EnvironmentPreviewViewModel Preview { get; }

    /// <summary>What the save did, once something was written; null if nothing was.</summary>
    public EnvironmentSaveResult? Result { get; private set; }

    /// <summary>Why the save was refused before anything was written, or null.</summary>
    public string? Refusal { get; private set; }

    private async void OnSave(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var deferral = args.GetDeferral();

        try
        {
            IsPrimaryButtonEnabled = false;
            var section = App.GetService<EnvironmentViewModel>();

            // Off the UI thread: a machine variable waits on the administrator
            // prompt, and the window must not look hung meanwhile.
            var result = await Task.Run(() => section.Save(Preview.Plan));

            if (result.Batch is null)
            {
                // Refused whole, nothing written. Kept open so the reason is
                // read; Save stays off, because the same plan would be refused
                // again until the page is refreshed.
                Refusal = result.Problem;
                Problem.Message = result.Problem;
                Problem.IsOpen = true;
                CloseButtonText = "Close";
                args.Cancel = true;
                return;
            }

            Result = result;
        }
        finally
        {
            deferral.Complete();
        }
    }
}
