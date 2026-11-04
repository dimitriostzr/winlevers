namespace WinLevers.Presentation;

/// <summary>A library this app is built on, for the About page.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="License">Its licence, as a short name.</param>
/// <param name="Url">Where it lives.</param>
public sealed record ThirdPartyNotice(string Name, string License, Uri Url);

/// <summary>Who made this, where it lives, and what it is built on.</summary>
/// <remarks>
/// Held here rather than in the About page's markup so the CLI, the README
/// generator or a crash report can say the same thing, and so the shape of
/// the version line can be tested.
/// </remarks>
public static class AppInfo
{
    /// <summary>The product name: a FlosForge app.</summary>
    public const string Name = "FlosForge WinLevers";

    /// <summary>The short name the app uses for itself in sentences.</summary>
    public const string ShortName = "WinLevers";

    /// <summary>Who built it.</summary>
    public const string Author = "FlosForge (Dimitrios T)";

    /// <summary>Where the author is on GitHub.</summary>
    public const string AuthorUrl = "https://github.com/dimitriostzr";

    /// <summary>The licence, as its SPDX identifier.</summary>
    /// <remarks>
    /// Permissive by decision. The project is unmaintained and published for
    /// anyone to take; the only condition is that the notice travels with it.
    /// </remarks>
    public const string LicenseName = "MIT";

    /// <summary>The licence in words, for the sentence on the About page.</summary>
    public const string LicenseTitle = "MIT License";

    /// <summary>Where the full licence text is published.</summary>
    public const string LicenseUrl = "https://opensource.org/license/mit";

    /// <summary>The source repository.</summary>
    public const string RepositoryUrl = "https://github.com/dimitriostzr/winlevers";

    /// <summary>Everything this app is built on, with its licence.</summary>
    public static IReadOnlyList<ThirdPartyNotice> ThirdParty { get; } =
    [
        new(".NET runtime", "MIT", new Uri("https://github.com/dotnet/runtime")),
        new("Windows App SDK and WinUI 3", "Microsoft Software License Terms", new Uri("https://github.com/microsoft/WindowsAppSDK")),
        new("CommunityToolkit.Mvvm", "MIT", new Uri("https://github.com/CommunityToolkit/dotnet")),
        new("Entity Framework Core", "MIT", new Uri("https://github.com/dotnet/efcore")),
        new("SQLitePCLRaw", "Apache-2.0", new Uri("https://github.com/ericsink/SQLitePCL.raw")),
        new("SQLite", "Public domain", new Uri("https://sqlite.org/")),
        new("Microsoft.Extensions.DependencyInjection", "MIT", new Uri("https://github.com/dotnet/runtime")),
        new("System.Diagnostics.EventLog", "MIT", new Uri("https://github.com/dotnet/runtime")),
        new("C#/WinRT", "MIT", new Uri("https://github.com/microsoft/CsWinRT")),
        new("Microsoft Edge WebView2 SDK", "Microsoft licence (BSD-style)", new Uri("https://aka.ms/webview2")),
    ];

    /// <summary>The version number alone, "0.2.0", for the title bar; empty when unknown.</summary>
    /// <remarks>The build after the plus sign is left to the tooltip and the About page, and an assembly version's fourth part, always 0, is dropped.</remarks>
    public static string ShortVersion(string? informational, string? assemblyVersion)
    {
        var value = string.IsNullOrWhiteSpace(informational) ? assemblyVersion : informational;

        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var plus = value.IndexOf('+');
        var number = plus < 0 ? value : value[..plus];
        var parts = number.Split('.');

        return parts.Length == 4 && parts[3] == "0" ? string.Join('.', parts[..3]) : number;
    }

    /// <summary>The version line: number, and the build when there is one.</summary>
    /// <remarks>
    /// The SDK writes the full commit hash after a plus sign. Seven characters
    /// are what GitHub shows and enough to find the commit; forty are noise.
    /// </remarks>
    public static string DescribeVersion(string? informational, string? assemblyVersion)
    {
        var value = string.IsNullOrWhiteSpace(informational) ? assemblyVersion : informational;

        if (string.IsNullOrWhiteSpace(value))
        {
            return "Version unknown";
        }

        var plus = value.IndexOf('+');

        if (plus < 0)
        {
            return $"Version {value}";
        }

        var number = value[..plus];
        var build = value[(plus + 1)..];

        if (build.Length > 7)
        {
            build = build[..7];
        }

        return $"Version {number} · build {build}";
    }
}
