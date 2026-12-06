using System.Windows;
using AudioPlayer.Core;

namespace AudioPlayer.Views;

public partial class TutorialWindow : Window
{
    private int _step;
    private const int Steps = 10;

    public TutorialWindow()
    {
        InitializeComponent();
        ShowStep(0);
    }

    private void ShowStep(int i)
    {
        _step = Math.Clamp(i, 0, Steps - 1);
        StepTitle.Text = Loc.T($"Tut{_step}Title");
        StepText.Text = Loc.T($"Tut{_step}Text");
        StepCounter.Text = $"{_step + 1} / {Steps}";
        BackBtn.IsEnabled = _step > 0;
        NextBtn.Content = _step == Steps - 1 ? Loc.T("Finish") : Loc.T("NextStep");
    }

    private void Back_Click(object sender, RoutedEventArgs e) => ShowStep(_step - 1);

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_step < Steps - 1) { ShowStep(_step + 1); return; }
        if (Owner is MainWindow mw && DontShow.IsChecked != true)
        {
            mw.ViewModel.Settings.ShowTutorialOnStart = true;
            mw.ViewModel.Settings.Save();
        }
        Close();
    }
}
