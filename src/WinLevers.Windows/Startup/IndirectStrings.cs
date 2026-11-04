using System.Runtime.InteropServices;

namespace WinLevers.Windows.Startup;

/// <summary>Turns Windows' indirect strings into the text they point at.</summary>
/// <remarks>
/// Services and Microsoft's tasks store their names as references such as
/// <c>@%SystemRoot%\system32\wuaueng.dll,-105</c> or <c>$(@%SystemRoot%\...,-101)</c>,
/// which the system looks up in the DLL's resources. Anything that is not
/// one, or cannot be resolved, is returned as it was.
/// </remarks>
public static partial class IndirectStrings
{
    /// <summary>The text an indirect string stands for, or the input unchanged.</summary>
    public static unsafe string Resolve(string text)
    {
        var source = text.Trim();

        if (source.StartsWith("$(", StringComparison.Ordinal) && source.EndsWith(')'))
        {
            source = source[2..^1];
        }

        if (!source.StartsWith('@'))
        {
            return text;
        }

        const int Size = 1024;
        var buffer = stackalloc char[Size];

        return SHLoadIndirectString(source, buffer, Size, IntPtr.Zero) == 0
            ? new string(buffer)
            : text;
    }

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int SHLoadIndirectString(string source, char* output, int outputLength, IntPtr reserved);
}
