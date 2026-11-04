using System.Runtime.InteropServices;
using WinLevers.Core.Updates;
using WinLevers.Windows.Programs;
using WinLevers.Windows.Registry;

namespace WinLevers.Windows.Updates;

/// <summary>Carries out jobs: winget for apps, Windows Update for Windows, the MDM bridge for the Store, and app removals.</summary>
/// <remarks>One per run: the Windows Update part keeps what its first search found.</remarks>
public sealed class WindowsUpdateExecutor : IUpdateExecutor
{
    private const string MdmNamespace = @"root\cimv2\mdm\dmmap";
    private const string AppManagement = "MDM_EnterpriseModernAppManagement_AppManagement01";

    private readonly WindowsUpdateAgent _windows = new();
    private readonly ProgramUninstaller _programs = new(new WindowsRegistry());

    /// <inheritdoc/>
    public UpdateOutcome Run(UpdateJob job, Action<string> phase) => job.Kind switch
    {
        UpdateJobKind.Winget => WingetCli.Upgrade(job, phase),
        UpdateJobKind.WindowsUpdate => _windows.Install(job, phase),
        UpdateJobKind.StoreScan => AskStore(job),
        UpdateJobKind.Uninstall => _programs.Run(job, phase),
        UpdateJobKind.Cleanup or UpdateJobKind.Dns or UpdateJobKind.Hosts or UpdateJobKind.RestorePoint or UpdateJobKind.Wifi or UpdateJobKind.Device => Tools.ToolJobs.Run(job, phase),
        _ => new UpdateOutcome(job.Id, UpdateStatus.Failed, "Unknown kind of update."),
    };

    /// <summary>Asks the Store to update every app it installed, through the call Intune makes.</summary>
    /// <remarks>
    /// The Store then works in the background, as it does when "Get updates"
    /// is pressed in its Downloads page, so the outcome is "started", not
    /// "updated". Needs administrator rights.
    /// </remarks>
    private static UpdateOutcome AskStore(UpdateJob job)
    {
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!)!;
            dynamic services = locator.ConnectServer(".", MdmNamespace);
            dynamic instances = services.InstancesOf(AppManagement);

            if ((int)instances.Count == 0)
            {
                return new UpdateOutcome(job.Id, UpdateStatus.Failed, "The Store's management interface is not available on this edition of Windows.");
            }

            instances.ItemIndex(0).ExecMethod_("UpdateScanMethod");

            return new UpdateOutcome(job.Id, UpdateStatus.Started,
                "The Store is updating its apps in the background. Its Downloads page shows how far it has got.");
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return new UpdateOutcome(job.Id, UpdateStatus.Failed, exception.HResult == unchecked((int)0x80041003)
                ? "Asking the Store needs administrator rights."
                : $"The Store did not take the request: {exception.Message.Trim()}");
        }
    }
}
