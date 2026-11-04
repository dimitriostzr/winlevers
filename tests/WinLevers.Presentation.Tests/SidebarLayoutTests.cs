using System.Text.Json;
using System.Text.Json.Serialization;
using WinLevers.Presentation.Settings;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The sidebar style setting, and which style Automatic draws for a window's height.</summary>
public sealed class SidebarLayoutTests
{
    [Theory]
    [InlineData(SidebarStyle.IconsAndLabels)]
    [InlineData(SidebarStyle.Compact)]
    [InlineData(SidebarStyle.IconsOnly)]
    public void A_chosen_style_is_kept_whatever_the_height(SidebarStyle chosen)
    {
        Assert.Equal(chosen, SidebarLayout.Resolve(chosen, 100, 20));
        Assert.Equal(chosen, SidebarLayout.Resolve(chosen, 5000, 3));
    }

    [Fact]
    public void Automatic_shows_labels_while_they_fit()
    {
        Assert.Equal(SidebarStyle.IconsAndLabels, SidebarLayout.Resolve(SidebarStyle.Automatic, 14 * 58, 14));
    }

    [Fact]
    public void Automatic_tightens_then_drops_labels_as_the_window_gets_shorter()
    {
        Assert.Equal(SidebarStyle.Compact, SidebarLayout.Resolve(SidebarStyle.Automatic, 14 * 58 - 1, 14));
        Assert.Equal(SidebarStyle.Compact, SidebarLayout.Resolve(SidebarStyle.Automatic, 14 * 40, 14));
        Assert.Equal(SidebarStyle.IconsOnly, SidebarLayout.Resolve(SidebarStyle.Automatic, 14 * 40 - 1, 14));
        Assert.Equal(SidebarStyle.IconsOnly, SidebarLayout.Resolve(SidebarStyle.Automatic, 50, 14));
    }

    [Fact]
    public void Automatic_shows_labels_before_the_window_is_laid_out()
    {
        Assert.Equal(SidebarStyle.IconsAndLabels, SidebarLayout.Resolve(SidebarStyle.Automatic, 0, 14));
    }

    [Fact]
    public void Each_style_is_narrower_and_shorter_than_the_one_before()
    {
        Assert.True(SidebarLayout.ColumnWidth(SidebarStyle.IconsAndLabels) > SidebarLayout.ColumnWidth(SidebarStyle.Compact));
        Assert.True(SidebarLayout.ColumnWidth(SidebarStyle.Compact) > SidebarLayout.ColumnWidth(SidebarStyle.IconsOnly));
        Assert.True(SidebarLayout.ItemHeight(SidebarStyle.IconsAndLabels) > SidebarLayout.ItemHeight(SidebarStyle.Compact));
        Assert.True(SidebarLayout.ItemHeight(SidebarStyle.Compact) > SidebarLayout.ItemHeight(SidebarStyle.IconsOnly));
    }

    [Fact]
    public void The_setting_defaults_to_icons_and_labels_and_survives_a_save()
    {
        Assert.Equal(SidebarStyle.IconsAndLabels, new UiSettings().Sidebar);

        var options = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };
        var json = JsonSerializer.Serialize(new UiSettings { Sidebar = SidebarStyle.IconsOnly }, options);

        Assert.Contains("\"IconsOnly\"", json, StringComparison.Ordinal);
        Assert.Equal(SidebarStyle.IconsOnly, JsonSerializer.Deserialize<UiSettings>(json, options)!.Sidebar);
    }

    [Fact]
    public void An_old_settings_file_without_the_setting_keeps_icons_and_labels()
    {
        var options = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };

        Assert.Equal(SidebarStyle.IconsAndLabels, JsonSerializer.Deserialize<UiSettings>("{\"Theme\":\"Dark\"}", options)!.Sidebar);
    }
}
