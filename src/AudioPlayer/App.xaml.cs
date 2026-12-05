using System.Windows;
using System.Windows.Threading;
using AudioPlayer.Core;

namespace AudioPlayer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Nunca deixar uma exceção derrubar a app durante um evento.
        DispatcherUnhandledException += (_, a) =>
        {
            Log.Error("UI", a.Exception);
            a.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception ex) Log.Error("Domain", ex); };
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("Task", a.Exception); a.SetObserved(); };

        base.OnStartup(e);
        var w = new Views.MainWindow();
        MainWindow = w;
        w.Show();
        if (e.Args.Length > 0 && System.IO.File.Exists(e.Args[0]) && e.Args[0].EndsWith(".audioplayer", StringComparison.OrdinalIgnoreCase))
            w.ViewModel.OpenProject(e.Args[0]);
    }
}
