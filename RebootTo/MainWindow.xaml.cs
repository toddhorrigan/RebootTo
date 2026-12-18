using System.Windows;
using System.Windows.Controls;

namespace RebootTo;

public partial class MainWindow : Window
{
    private readonly BcdService _bcd = new();
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await RefreshAsync();
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        RefreshButton.IsEnabled = !busy;
        RestartButton.IsEnabled = !busy && EntriesList.SelectedItem is BootEntry;
        EntriesList.IsEnabled = !busy;
    }

    private async Task RefreshAsync()
    {
        SetBusy(true);
        StatusText.Text = "Reading Windows boot entries...";
        EntriesList.ItemsSource = null;
        try
        {
            var entries = await _bcd.GetBootEntriesAsync();
            EntriesList.ItemsSource = entries;
            StatusText.Text = entries.Count == 0
                ? "No Windows OS loader entries were found. Nothing has been changed."
                : $"Found {entries.Count} Windows boot entr{(entries.Count == 1 ? "y" : "ies")}. Select one to continue.";
        }
        catch (Exception ex)
        {
            AppLog.Write("Reading boot entries failed: " + ex);
            StatusText.Text = "Could not read boot entries. See the log for details.";
            MessageBox.Show(ex.Message, "Unable to read boot entries", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { SetBusy(false); }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private void EntriesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RestartButton is not null) RestartButton.IsEnabled = !_busy && EntriesList.SelectedItem is BootEntry;
    }

    private async void RestartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || EntriesList.SelectedItem is not BootEntry selected) return;
        var answer = MessageBox.Show(
            $"Restart this computer into:\n\n{selected.Description}\n{selected.Identifier}\n\n" +
            "Save your work in all applications before proceeding. " +
            "Windows will restart immediately if you confirm.\n\nProceed?",
            "Confirm one-time restart", MessageBoxButton.YesNo, MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        SetBusy(true);
        try
        {
            StatusText.Text = "Setting one-time boot selection...";
            await _bcd.SetNextBootAsync(selected);
            StatusText.Text = "Boot selection saved. Requesting Windows restart...";
            await _bcd.RestartAsync();
            Close();
        }
        catch (Exception ex)
        {
            AppLog.Write("Restart workflow failed: " + ex);
            StatusText.Text = "Restart did not complete. Check the log. A one-time boot selection may already be set.";
            MessageBox.Show(ex.Message + "\n\nIf the boot selection was already saved, it may affect the next restart.",
                "Restart not completed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { SetBusy(false); }
    }
}
