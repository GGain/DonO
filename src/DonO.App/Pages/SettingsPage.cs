// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.IO;
using DonO.App.Infrastructure;
using DonO.Core;
using DonO.Core.Disks;

namespace DonO.App.Pages;

/// <summary>Settings (DESIGN §A5.2, 7): where things are kept, and About & Support (FR-25). The cleaning settings come later.</summary>
public sealed class SettingsPage
{
    public SettingsPage(DupesPage duplicates)
    {
        Duplicates = duplicates;
        OpenData = new Command(() => OpenFolder(ProductInfo.UserDataDirectory));
        OpenReports = new Command(() => OpenFolder(ProductInfo.ReportsDirectory));
        OpenLicense = new Command(OpenLicenseText);
    }

    public string Version => ProductInfo.Version;

    public string Copyright => ProductInfo.Copyright;

    public string LicenseNotice => ProductInfo.LicenseNotice;

    public string DataFolder => ProductInfo.UserDataDirectory;

    public string ReportsFolder => ProductInfo.ReportsDirectory;

    public string DiskHistory => DiskHistoryStore.DefaultPath;

    public DupesPage Duplicates { get; }

    public IReadOnlyList<string> Later { get; } =
    [
        "Khu cách ly: giữ trên cùng ổ hay sang ổ khác, giữ bao lâu.",
        "Thư mục dự án để quét các thư mục build.",
        "Ngôn ngữ (Tiếng Việt, English).",
        "Cập nhật rule và các mục đã tắt.",
    ];

    public Command OpenData { get; }

    public Command OpenReports { get; }

    public Command OpenLicense { get; }

    /// <summary>Opens a folder in Explorer; a folder not made yet is said so instead.</summary>
    internal static void OpenFolder(string folder)
    {
        if (!Directory.Exists(folder))
        {
            System.Windows.MessageBox.Show($"Thư mục chưa có: {folder}\n\nDọn Ổ tạo thư mục này khi cần ghi vào lần đầu.", "Dọn Ổ");
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder } });
    }

    private static void OpenLicenseText()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "LICENSE.txt");
        var target = File.Exists(file) ? file : ProductInfo.LicenseUrl;
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }
}
