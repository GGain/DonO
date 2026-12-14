// SPDX-License-Identifier: GPL-3.0-or-later

using System.Windows;
using System.Windows.Threading;

namespace DonO.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // An error nobody planned for is told in words, and the window stays: nothing runs in the background unasked (DESIGN §A5.1).
        DispatcherUnhandledException += OnUnhandled;
        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        MessageBox.Show(
            MainWindow,
            "Dọn Ổ gặp một lỗi không lường trước nên việc đang làm đã dừng.\n\nChi tiết: " + e.Exception.Message,
            "Dọn Ổ",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }
}
