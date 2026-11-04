using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using WinLevers.Presentation.Profiles;

namespace WinLevers.App.Services;

/// <summary>Hands a profile opened from Explorer to the WinLevers window already open, instead of starting another.</summary>
/// <remarks>
/// A named pipe per user, created with <see cref="PipeOptions.CurrentUserOnly"/>,
/// so only this account can connect, and only a path is passed: the open
/// window reads the file itself, checks it, and shows it for review, as it
/// does for one opened from its own Open a file button. Nothing is applied.
/// </remarks>
internal static class SingleInstance
{
    private static string PipeName
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return $"WinLevers-open-{identity.User?.Value ?? "user"}";
        }
    }

    /// <summary>Passes a profile to a WinLevers window already open; false when there is none.</summary>
    public static bool TrySend(string path)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(400);

            var bytes = Encoding.UTF8.GetBytes(path);
            pipe.Write(bytes);
            pipe.Flush();
            return true;
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Listens for profiles from later launches for as long as the app runs, and passes each on.</summary>
    /// <param name="open">Called, off the window's thread, with each path that is a .winlevers file that exists.</param>
    public static void Listen(Action<string> open)
    {
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync();

                    using var reader = new StreamReader(pipe, Encoding.UTF8);
                    var buffer = new char[2048];
                    var read = await reader.ReadBlockAsync(buffer);
                    var path = new string(buffer, 0, read).Trim();

                    if (path.EndsWith(SettingsProfile.Extension, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                    {
                        open(path);
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Another WinLevers already listens, or a sender gave up:
                    // wait a moment and listen again.
                    await Task.Delay(1000);
                }
            }
        });
    }
}
