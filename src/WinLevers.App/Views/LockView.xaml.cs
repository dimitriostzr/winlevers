using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WinLevers.Presentation.Lock;

namespace WinLevers.App.Views;

/// <summary>The lock screen laid over the window while it is locked.</summary>
public sealed partial class LockView : UserControl
{
    /// <summary>Creates the screen.</summary>
    public LockView()
    {
        Lock = App.GetService<AppLock>();
        InitializeComponent();
    }

    /// <summary>The lock.</summary>
    public AppLock Lock { get; }

    /// <summary>Clears the box and puts the cursor in it.</summary>
    public void Prepare()
    {
        PasscodeBox.Password = string.Empty;
        PasscodeBox.Focus(FocusState.Programmatic);
    }

    private void Unlock_Click(object sender, RoutedEventArgs e) => TryUnlock();

    private void Passcode_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == global::Windows.System.VirtualKey.Enter)
        {
            TryUnlock();
            e.Handled = true;
        }
    }

    private void TryUnlock()
    {
        if (!Lock.TryUnlock(PasscodeBox.Password))
        {
            PasscodeBox.Password = string.Empty;
            PasscodeBox.Focus(FocusState.Programmatic);
        }
    }
}
