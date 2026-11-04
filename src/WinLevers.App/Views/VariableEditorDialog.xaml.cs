using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.EnvVars;

namespace WinLevers.App.Views;

/// <summary>Creates or edits one variable. Writes nothing; Review leads to the preview, which saves.</summary>
public sealed partial class VariableEditorDialog : ContentDialog
{
    /// <summary>Creates the dialog over an editor.</summary>
    public VariableEditorDialog(VariableEditorViewModel editor)
    {
        Editor = editor;

        InitializeComponent();
    }

    /// <summary>The variable being edited.</summary>
    public VariableEditorViewModel Editor { get; }

    // Typing into an entry's box does not select its row, and the buttons
    // beside the list act on the selected row, so focus selects it.
    private void Item_GotFocus(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is EditableItem item)
        {
            Editor.SelectedItem = item;
        }
    }
}
