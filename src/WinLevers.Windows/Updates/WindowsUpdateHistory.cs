using System.Runtime.InteropServices;
using WinLevers.Core.Updates;

namespace WinLevers.Windows.Updates;

/// <summary>Windows Update's history, as Settings > Windows Update > Update history shows it.</summary>
/// <remarks>
/// IUpdateSearcher.QueryHistory needs no administrator rights. Late-bound
/// like <see cref="WindowsUpdateAgent"/>.
/// </remarks>
public sealed class WindowsUpdateHistory : IUpdateHistory
{
    // UpdateOperation: installation, uninstallation.
    private const int Uninstallation = 2;

    // OperationResultCode: succeeded, succeeded with errors.
    private const int Succeeded = 2;
    private const int SucceededWithErrors = 3;

    /// <inheritdoc/>
    public Task<IReadOnlyList<InstalledUpdate>> ReadAsync(int limit, CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<InstalledUpdate>>(() =>
        {
            var updates = new List<InstalledUpdate>();

            try
            {
                dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", throwOnError: true)!)!;
                session.ClientApplicationID = "WinLevers";
                dynamic searcher = session.CreateUpdateSearcher();

                var count = Math.Min(limit, (int)searcher.GetTotalHistoryCount());

                if (count <= 0)
                {
                    return updates;
                }

                dynamic history = searcher.QueryHistory(0, count);

                for (var i = 0; i < (int)history.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    dynamic entry = history.Item(i);
                    string title = entry.Title ?? string.Empty;

                    // Entries Windows could not name are noise.
                    if (title.Length == 0)
                    {
                        continue;
                    }

                    var categories = new List<string>();

                    try
                    {
                        for (var c = 0; c < (int)entry.Categories.Count; c++)
                        {
                            categories.Add((string)entry.Categories.Item(c).Name);
                        }
                    }
                    catch (Exception exception) when (exception is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
                    {
                        // Older entries have no categories; the title is enough.
                    }

                    var when = (DateTime)entry.Date;
                    int result = entry.ResultCode;
                    int operation = entry.Operation;

                    updates.Add(new InstalledUpdate(
                        new DateTimeOffset(DateTime.SpecifyKind(when, DateTimeKind.Utc)),
                        title,
                        UpdateClassifier.KindOf(title, categories),
                        result is Succeeded or SucceededWithErrors,
                        operation == Uninstallation));
                }
            }
            catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or UnauthorizedAccessException)
            {
                // What was read is still worth showing.
            }

            return [.. updates.OrderByDescending(u => u.When)];
        }, cancellationToken);
}
