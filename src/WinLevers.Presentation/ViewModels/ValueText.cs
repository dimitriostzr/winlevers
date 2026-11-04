using WinLevers.Core.Registry;

namespace WinLevers.Presentation.ViewModels;

/// <summary>A registry value in words, for tables.</summary>
public static class ValueText
{
    /// <summary>"DWORD 1", "\"text\"", "binary, 8 bytes", or "not set".</summary>
    public static string Of(RegistryValue? value) => value?.Kind switch
    {
        null => "not set",
        RegistryValueKind.DWord => $"DWORD {value.Data}",
        RegistryValueKind.QWord => $"QWORD {value.Data}",
        RegistryValueKind.Binary => $"binary, {((byte[])value.Data).Length} bytes",
        RegistryValueKind.ExpandString => $"\"{value.Data}\" (expandable)",
        _ => $"\"{value.Data}\"",
    };
}
