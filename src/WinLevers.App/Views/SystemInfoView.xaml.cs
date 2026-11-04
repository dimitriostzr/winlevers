using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.SystemInfo;

namespace WinLevers.App.Views;

/// <summary>The System page: hardware, Windows and addresses. Reads only.</summary>
public sealed partial class SystemInfoView : UserControl
{
    /// <summary>Creates the page.</summary>
    public SystemInfoView()
    {
        ViewModel = App.GetService<SystemInfoViewModel>();
        Live = App.GetService<LiveLoad>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public SystemInfoViewModel ViewModel { get; }

    /// <summary>The last minute of processor, memory and network use.</summary>
    public LiveLoad Live { get; }

    /// <summary>Reads the first time the page is opened.</summary>
    public Task ShowAsync() => ViewModel.ShowAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void LookUp_Click(object sender, RoutedEventArgs e) => await ViewModel.LookUpPublicAddressAsync();

    private void CopyAll_Click(object sender, RoutedEventArgs e) => Copy(ViewModel.AsText());

    private void CopySection_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is InfoSectionRow section)
        {
            Copy(section.AsText());
        }
    }

    private static void Copy(string text)
    {
        var package = new global::Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(text);
        global::Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
    }
}
