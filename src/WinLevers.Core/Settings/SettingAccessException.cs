namespace WinLevers.Core.Settings;

/// <summary>Thrown when a setting cannot be read or written.</summary>
/// <remarks>
/// The one failure the apply pipeline expects. Every store translates its own
/// failures, a refused registry ACL, a task the user may not change, a service
/// the Service Control Manager will not reconfigure, into this type, so one
/// refused setting fails one change instead of ending the batch.
/// </remarks>
public class SettingAccessException : Exception
{
    /// <summary>Creates the exception with a message for the user.</summary>
    public SettingAccessException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and its underlying cause.</summary>
    public SettingAccessException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
