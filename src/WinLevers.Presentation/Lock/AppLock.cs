using System.Security.Cryptography;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WinLevers.Presentation.Lock;

/// <summary>The app lock's settings, saved with the others.</summary>
/// <remarks>
/// The passcode itself is never stored: only a salted PBKDF2 hash of it.
/// </remarks>
public sealed class LockSettings
{
    /// <summary>The passcode's hash, base64, or null when no passcode is set.</summary>
    public string? Hash { get; set; }

    /// <summary>The hash's salt, base64.</summary>
    public string? Salt { get; set; }

    /// <summary>How many PBKDF2 rounds the hash took.</summary>
    public int Iterations { get; set; } = AppLock.DefaultIterations;

    /// <summary>Minutes without input before the app locks itself; 0 for never.</summary>
    public int AutoLockMinutes { get; set; }

    /// <summary>Whether the app starts locked.</summary>
    public bool LockOnStart { get; set; } = true;
}

/// <summary>Locks the window behind a passcode, by hand or after a while without input.</summary>
/// <remarks>
/// This keeps hands off an open window: a colleague at your desk, a child
/// at the family PC. It is not a security boundary. Anyone who can sign in
/// as you can edit the settings file and remove the passcode, so it is
/// never a reason to leave the PC itself unlocked. Wrong attempts slow down:
/// after five, each next try waits longer, up to fifteen minutes.
/// </remarks>
public sealed partial class AppLock : ObservableObject
{
    /// <summary>PBKDF2-SHA256 rounds for a new hash.</summary>
    public const int DefaultIterations = 210_000;

    /// <summary>The shortest passcode accepted.</summary>
    public const int MinimumLength = 4;

    private const int FreeAttempts = 5;

    private readonly Func<LockSettings> _settings;
    private readonly Action _save;
    private readonly TimeProvider _clock;
    private DateTimeOffset _lastActivity;
    private DateTimeOffset _waitUntil = DateTimeOffset.MinValue;
    private int _failures;
    private TaskCompletionSource _unlocked = Unlocked();

    /// <summary>Creates the lock over the saved settings.</summary>
    public AppLock(Func<LockSettings> settings, Action save, TimeProvider? clock = null)
    {
        _settings = settings;
        _save = save;
        _clock = clock ?? TimeProvider.System;
        _lastActivity = _clock.GetUtcNow();
    }

    /// <summary>Whether the window is locked now.</summary>
    [ObservableProperty]
    public partial bool IsLocked { get; private set; }

    /// <summary>What the lock screen says under the passcode box.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>Whether a passcode is set.</summary>
    public bool HasPasscode => _settings().Hash is { Length: > 0 };

    /// <summary>Minutes without input before locking, 0 for never.</summary>
    public int AutoLockMinutes => _settings().AutoLockMinutes;

    /// <summary>Locks at start-up if a passcode is set and the user asked for it.</summary>
    public void OnStart()
    {
        if (HasPasscode && _settings().LockOnStart)
        {
            Lock();
        }
    }

    /// <summary>Locks now, if there is a passcode to unlock with.</summary>
    public void Lock()
    {
        if (!HasPasscode || IsLocked)
        {
            return;
        }

        _unlocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Message = string.Empty;
        IsLocked = true;
    }

    /// <summary>Completes when the window is unlocked, at once if it is not locked.</summary>
    public Task WhenUnlockedAsync() => IsLocked ? _unlocked.Task : Task.CompletedTask;

    /// <summary>Tries a passcode; returns whether it unlocked.</summary>
    public bool TryUnlock(string passcode)
    {
        if (!IsLocked)
        {
            return true;
        }

        var now = _clock.GetUtcNow();

        if (now < _waitUntil)
        {
            Message = $"Too many wrong tries. Try again in {Seconds(_waitUntil - now)}.";
            return false;
        }

        if (!Matches(passcode))
        {
            _failures++;

            if (_failures >= FreeAttempts)
            {
                var wait = TimeSpan.FromSeconds(Math.Min(30 * Math.Pow(2, _failures - FreeAttempts), 15 * 60));
                _waitUntil = now + wait;
                Message = $"Wrong passcode. Try again in {Seconds(wait)}.";
            }
            else
            {
                Message = "Wrong passcode.";
            }

            return false;
        }

        _failures = 0;
        _lastActivity = now;
        Message = string.Empty;
        IsLocked = false;
        _unlocked.TrySetResult();
        return true;
    }

    /// <summary>Sets or changes the passcode.</summary>
    /// <param name="current">The passcode now, when one is set.</param>
    /// <param name="next">The new one.</param>
    /// <returns>Null when it was set, else why not.</returns>
    public string? SetPasscode(string? current, string next)
    {
        if (HasPasscode && !Matches(current ?? string.Empty))
        {
            return "The current passcode is not right.";
        }

        if (next.Length < MinimumLength)
        {
            return $"A passcode has at least {MinimumLength} characters.";
        }

        var settings = _settings();
        var salt = RandomNumberGenerator.GetBytes(16);

        settings.Salt = Convert.ToBase64String(salt);
        settings.Iterations = DefaultIterations;
        settings.Hash = Convert.ToBase64String(Hash(next, salt, DefaultIterations));
        _save();
        OnPropertyChanged(nameof(HasPasscode));
        return null;
    }

    /// <summary>Removes the passcode, which turns the lock off.</summary>
    /// <returns>Null when it was removed, else why not.</returns>
    public string? RemovePasscode(string current)
    {
        if (!Matches(current))
        {
            return "The passcode is not right.";
        }

        var settings = _settings();
        settings.Hash = null;
        settings.Salt = null;
        _save();
        OnPropertyChanged(nameof(HasPasscode));
        return null;
    }

    /// <summary>Records input, which postpones the automatic lock.</summary>
    public void Touch() => _lastActivity = _clock.GetUtcNow();

    /// <summary>Locks when there has been no input for the chosen time; called every few seconds.</summary>
    public void Tick()
    {
        var minutes = AutoLockMinutes;

        if (minutes > 0 && !IsLocked && _clock.GetUtcNow() - _lastActivity >= TimeSpan.FromMinutes(minutes))
        {
            Lock();
        }
    }

    private bool Matches(string passcode)
    {
        var settings = _settings();

        if (settings.Hash is not { Length: > 0 } stored || settings.Salt is not { Length: > 0 } salt)
        {
            return false;
        }

        try
        {
            var expected = Convert.FromBase64String(stored);
            var actual = Hash(passcode, Convert.FromBase64String(salt), settings.Iterations);
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] Hash(string passcode, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passcode), salt, iterations, HashAlgorithmName.SHA256, 32);

    private static string Seconds(TimeSpan wait) =>
        wait.TotalSeconds < 90 ? $"{Math.Ceiling(wait.TotalSeconds)} seconds" : $"{Math.Ceiling(wait.TotalMinutes)} minutes";

    private static TaskCompletionSource Unlocked()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }
}
