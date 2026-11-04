using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation;
using WinLevers.Presentation.Settings;

namespace WinLevers.App.Controls;

/// <summary>A small button that searches the web for what it sits next to, in the default browser.</summary>
/// <remarks>
/// The engine is the one chosen in Settings. Nothing is sent until the
/// button is clicked, and then only by the browser.
/// </remarks>
public sealed partial class SearchWebButton : Button
{
    /// <summary>What to search for.</summary>
    public static readonly DependencyProperty QueryProperty = DependencyProperty.Register(
        nameof(Query), typeof(string), typeof(SearchWebButton), new PropertyMetadata(string.Empty, (d, _) => ((SearchWebButton)d).Describe()));

    /// <summary>Creates the button.</summary>
    public SearchWebButton()
    {
        Content = new FontIcon { Glyph = "", FontSize = 12 };
        Padding = new Thickness(7, 5, 7, 5);
        MinWidth = 0;
        MinHeight = 0;
        CornerRadius = new CornerRadius(4);
        VerticalAlignment = VerticalAlignment.Center;
        ProtectedCursor = Microsoft.UI.Input.InputSystemCursor.Create(Microsoft.UI.Input.InputSystemCursorShape.Hand);

        // Lightweight styling: the template asks its own resources first, so
        // these override the hover and press colours for this button only.
        Resources["ButtonBackgroundPointerOver"] = Brush("AccentFillColorDefaultBrush");
        Resources["ButtonBorderBrushPointerOver"] = Brush("AccentFillColorDefaultBrush");
        Resources["ButtonForegroundPointerOver"] = Brush("TextOnAccentFillColorPrimaryBrush");
        Resources["ButtonBackgroundPressed"] = Brush("AccentFillColorTertiaryBrush");
        Resources["ButtonBorderBrushPressed"] = Brush("AccentFillColorTertiaryBrush");
        Resources["ButtonForegroundPressed"] = Brush("TextOnAccentFillColorPrimaryBrush");
        Click += async (_, _) => await OpenAsync();
        Describe();
    }

    /// <summary>What to search for.</summary>
    public string Query
    {
        get => (string)GetValue(QueryProperty);
        set => SetValue(QueryProperty, value);
    }

    private static object Brush(string key) =>
        Application.Current.Resources.TryGetValue(key, out var brush) ? brush : ThemeBrushes.Find(key);

    private static SearchEngine Engine => App.GetService<UiSettingsStore>().Current.SearchEngine;

    private void Describe()
    {
        var text = $"Search {WebSearch.NameOf(Engine)} for “{Query}”";
        ToolTipService.SetToolTip(this, text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, text);
    }

    private async Task OpenAsync()
    {
        if (string.IsNullOrWhiteSpace(Query))
        {
            return;
        }

        try
        {
            await global::Windows.System.Launcher.LaunchUriAsync(WebSearch.For(Engine, Query));
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log("SearchWeb", exception);
        }
    }
}
