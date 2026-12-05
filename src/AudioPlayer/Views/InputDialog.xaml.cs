using System.Windows;
using AudioPlayer.Core;

namespace AudioPlayer.Views;

public partial class InputDialog : Window
{
    public string Value => ValueBox.Text ?? "";
    public bool Option => OptionBox.IsChecked == true;

    public InputDialog(string title, string prompt, string value, IEnumerable<string>? suggestions = null, string? option = null)
    {
        InitializeComponent();
        Title = title;
        PromptText.Text = prompt;
        if (suggestions != null) foreach (var s in suggestions) ValueBox.Items.Add(s);
        ValueBox.Text = value;
        CancelBtn.Content = Loc.T("Cancel");
        if (option != null) { OptionBox.Content = option; OptionBox.Visibility = Visibility.Visible; }
        Loaded += (_, _) => ValueBox.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
