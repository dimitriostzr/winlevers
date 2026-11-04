using WinLevers.Core.Registry;

namespace WinLevers.Data.Json;

/// <summary>A registry value's type and data, in a form JSON can hold.</summary>
/// <remarks>
/// The kind is stored alongside the data rather than inferred from it. A
/// restore that turned a REG_EXPAND_SZ back into a REG_SZ would put back
/// text that no longer expands, which looks identical in a grid and behaves
/// differently on the machine.
///
/// Shared by the snapshots and the administrator helper's plan file, so a
/// value means the same thing in both.
/// </remarks>
internal sealed record ValueDto(RegistryValueKind Kind, string? Text, string? Base64, long? Number)
{
    public static ValueDto? From(RegistryValue? value) => value?.Kind switch
    {
        null => null,
        RegistryValueKind.Binary => new(value.Kind, null, System.Convert.ToBase64String(value.AsBinary()!), null),
        RegistryValueKind.DWord or RegistryValueKind.QWord => new(value.Kind, null, null, value.AsInteger()),
        _ => new(value.Kind, value.AsString(), null, null),
    };

    public RegistryValue ToValue() => Kind switch
    {
        RegistryValueKind.String => RegistryValue.String(Text ?? string.Empty),
        RegistryValueKind.ExpandString => RegistryValue.ExpandString(Text ?? string.Empty),
        RegistryValueKind.Binary => RegistryValue.Binary(System.Convert.FromBase64String(Base64 ?? string.Empty)),
        RegistryValueKind.DWord => RegistryValue.DWord((int)(Number ?? 0)),
        RegistryValueKind.QWord => RegistryValue.QWord(Number ?? 0),
        _ => throw new InvalidDataException($"Unknown value kind {Kind}."),
    };
}
