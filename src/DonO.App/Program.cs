// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Workflows;

namespace DonO.App;

/// <summary>Entry point of DonO.exe: the window, or the elevated helper that only reads SMART (DESIGN §B9).</summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is [ElevatedDiskRead.WorkerFlag, .. var rest])
        {
            return ElevatedDiskRead.Worker(rest);
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
