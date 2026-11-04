using System.Runtime.InteropServices;
using WinLevers.Core.Startup;

namespace WinLevers.Windows.Startup;

/// <summary>The user's and everyone's Startup folders, with shortcuts resolved to what they start.</summary>
public sealed class WindowsStartupFolders : IStartupFolders
{
    /// <inheritdoc/>
    public IReadOnlyList<StartupFile> List()
    {
        var files = new List<StartupFile>();

        Add(files, Environment.GetFolderPath(Environment.SpecialFolder.Startup), allUsers: false);
        Add(files, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), allUsers: true);

        return files;
    }

    private static void Add(List<StartupFile> files, string folder, bool allUsers)
    {
        if (folder.Length == 0)
        {
            return;
        }

        try
        {
            foreach (var path in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(path);

                // Explorer's own folder settings, not something it starts.
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                files.Add(new StartupFile(allUsers, name, path, CommandOf(path), File.GetCreationTimeUtc(path)));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An unreadable folder starts nothing this user can see either.
        }
    }

    // A shortcut's target and arguments; any other file starts itself.
    private static string CommandOf(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            return $"\"{path}\"";
        }

        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");

            if (type is null)
            {
                return $"\"{path}\"";
            }

            dynamic shell = Activator.CreateInstance(type)!;
            var shortcut = shell.CreateShortcut(path);
            string target = shortcut.TargetPath ?? string.Empty;
            string arguments = shortcut.Arguments ?? string.Empty;

            if (target.Length == 0)
            {
                return $"\"{path}\"";
            }

            return arguments.Length == 0 ? $"\"{target}\"" : $"\"{target}\" {arguments}";
        }
        catch (Exception exception) when (exception is COMException or UnauthorizedAccessException
                                              or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return $"\"{path}\"";
        }
    }
}
