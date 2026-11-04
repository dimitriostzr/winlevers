using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.Profiles;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.App.Services;

/// <summary>Moving a profile between the library, the editor, the review page and files.</summary>
internal static class ProfileFlow
{
    private static ProfilesViewModel Profiles => App.GetService<ProfilesViewModel>();

    /// <summary>Asks for a .winlevers file and opens it for review.</summary>
    public static async Task OpenFileAsync(XamlRoot root)
    {
        // .json too: the permission profiles the privacy overview saves.
        if (await FileDialogs.PickPathAsync(root, SettingsProfile.Extension, ".json") is { } path)
        {
            await OpenPathAsync(root, path);
        }
    }

    /// <summary>Reads a .winlevers file and opens it for review, saying why when it cannot.</summary>
    public static async Task OpenPathAsync(XamlRoot root, string path)
    {
        SettingsProfile profile;

        try
        {
            if (new FileInfo(path).Length > SettingsProfile.MaxBytes)
            {
                throw new InvalidDataException("This file is too large to be a WinLevers profile.");
            }

            profile = SettingsProfile.FromJson(await File.ReadAllTextAsync(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            await FileDialogs.MessageAsync(root, "Could not open the profile", exception.Message);
            return;
        }

        await ReviewAsync(root, profile, path);
    }

    /// <summary>Opens a profile on the review page.</summary>
    public static async Task ReviewAsync(XamlRoot root, SettingsProfile profile, string source)
    {
        if (!await PageOnAsync(root, LensKind.ProfileApply, "Review and apply"))
        {
            return;
        }

        await Profiles.OpenAsync(profile, source);
        App.GetService<ShellViewModel>().Show(LensKind.ProfileApply);
    }

    /// <summary>Opens a profile in the editor, after asking if that would throw away unsaved work.</summary>
    public static async Task EditAsync(XamlRoot root, SettingsProfile profile, string? path)
    {
        if (!await PageOnAsync(root, LensKind.ProfileEditor, "Build or edit") || !await MayReplaceEditorAsync(root))
        {
            return;
        }

        await Profiles.BeginEditAsync(profile, path);
        App.GetService<ShellViewModel>().Show(LensKind.ProfileEditor);
    }

    /// <summary>Starts a new profile in the editor, after asking if that would throw away unsaved work.</summary>
    public static async Task NewAsync(XamlRoot root)
    {
        if (!await PageOnAsync(root, LensKind.ProfileEditor, "Build or edit") || !await MayReplaceEditorAsync(root))
        {
            return;
        }

        await Profiles.BeginNewAsync();
        App.GetService<ShellViewModel>().Show(LensKind.ProfileEditor);
    }

    /// <summary>Whether the profile being built may be replaced: it has nothing unsaved, or the user says so.</summary>
    public static async Task<bool> MayReplaceEditorAsync(XamlRoot root)
    {
        if (!Profiles.IsDirty)
        {
            return true;
        }

        var dialog = new ContentDialog
        {
            Title = "Discard the profile being built?",
            Content = $"“{Profiles.BuildProfile().Name}” has changes that are not saved.",
            PrimaryButtonText = "Discard",
            CloseButtonText = "Keep editing",
            DefaultButton = ContentDialogButton.Close,
        }.In(root);

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    // A page turned off in Settings cannot be opened; say so rather than
    // change things behind a button that then seems to do nothing.
    private static async Task<bool> PageOnAsync(XamlRoot root, LensKind page, string name)
    {
        if (App.GetService<ShellViewModel>().Features.IsOn(page))
        {
            return true;
        }

        await FileDialogs.MessageAsync(root, $"{name} is turned off", $"Turn on {name} under Profiles in Settings → Features to use it.");
        return false;
    }

    /// <summary>Asks where to save a copy of a profile, to send to someone.</summary>
    public static Task<bool> ExportAsync(XamlRoot root, SettingsProfile profile) =>
        FileDialogs.SaveTextAsync(root, "WinLevers profile", SettingsProfile.Extension,
            Path.GetFileNameWithoutExtension(ProfileLibrary.FileNameFor(profile.Name)), _ => profile.ToJson());
}
