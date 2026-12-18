using System.Windows;

namespace RebootTo;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Write("Unexpected UI error: " + args.Exception);
            MessageBox.Show("An unexpected error occurred. See the application log for details.\n\n" +
                            args.Exception.Message, "RebootTo", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
    }
}
