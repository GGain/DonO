// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Windows;
using DonO.App.Infrastructure;
using DonO.App.Pages;

namespace DonO.App;

public partial class MainWindow : Window
{
    private readonly Shell _shell = new();
    private bool _stopped;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _shell;
    }

    private void ShowSupport(object sender, RoutedEventArgs e) => new SupportWindow { Owner = this }.ShowDialog();

    /// <summary>
    /// A run still going is asked about first. Closing cancels it and waits a little, so that what it already compared
    /// is saved for next time, then closes.
    /// </summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        var busy = _shell.Sections.Select(s => s.Page).OfType<IRunning>().Where(p => p.IsRunning).ToList();
        if (_stopped || busy.Count == 0)
        {
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;
        if (MessageBox.Show(
                this,
                "Một việc vẫn đang chạy. Đóng Dọn Ổ thì việc đó dừng lại; phần đã so được giữ lại cho lần sau.\n\nVẫn đóng?",
                "Dọn Ổ",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            return;
        }

        IsEnabled = false;
        Title = "Dọn Ổ – đang dừng...";
        foreach (var page in busy)
        {
            page.Cancel();
        }

        await Task.WhenAny(Task.WhenAll(busy.Select(p => p.Finished)), Task.Delay(TimeSpan.FromSeconds(30)));
        _stopped = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        TemporaryReports.DeleteAll();
        base.OnClosed(e);
    }
}
