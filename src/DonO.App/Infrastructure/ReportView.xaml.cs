// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using DonO.App.Pages;
using DonO.DupScan;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using DonO.Core;
using Microsoft.Web.WebView2.Core;

namespace DonO.App.Infrastructure;

/// <summary>
/// Shows an HTML report of Dọn Ổ inside the window through WebView2. The reports are self-contained and load nothing;
/// a link to the web opens in the default browser, and a link to another report next to it opens here.
/// </summary>
public partial class ReportView : UserControl
{
    public static readonly DependencyProperty ReportPathProperty = DependencyProperty.Register(
        nameof(ReportPath), typeof(string), typeof(ReportView), new PropertyMetadata(null, (d, e) => _ = ((ReportView)d).ShowAsync()));

    public static readonly DependencyProperty TabProperty = DependencyProperty.Register(
        nameof(Tab), typeof(string), typeof(ReportView), new PropertyMetadata(null));

    private static Task<CoreWebView2Environment>? environment;
    private bool _ready;
    private AnalysisSession? _session;
    private string? _address;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        var session = _session;
        if (session == null || _address == null || args.Source.Split('#')[0] != _address) return;
        var json = args.WebMessageAsJson;
        if (json.Length > 8192) return;
        int request = 0;
        string response;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var msg = doc.RootElement;
            request = msg.GetProperty("request").GetInt32();
            if (msg.GetProperty("action").GetString() == "export")
            {
                var ids = msg.GetProperty("ids").Deserialize<int[]>() ?? [];
                var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "HTML|*.html", FileName = "so-sanh.html" };
                if (dialog.ShowDialog() == true)
                {
                    var file = dialog.FileName;
                    await Task.Run(() => session.Export(file, ids));
                    response = "true";
                }
                else response = "false";
            }
            else
            {
                await _gate.WaitAsync();
                try { response = await Task.Run(() => session.QueryJson(json)); }
                finally { _gate.Release(); }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or JsonException or InvalidOperationException
            or KeyNotFoundException or UnauthorizedAccessException or FormatException)
        {
            response = JsonSerializer.Serialize(new { error = ex.Message });
        }
        if (session == _session && Browser.CoreWebView2 is { } core && core.Source.Split('#')[0] == _address)
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { request, result = JsonSerializer.Deserialize<JsonElement>(response) }));
    }

    public ReportView() => InitializeComponent();

    /// <summary>The report file to show, or null for none.</summary>
    public string? ReportPath
    {
        get => (string?)GetValue(ReportPathProperty);
        set => SetValue(ReportPathProperty, value);
    }

    /// <summary>The tab of the report to open first, as the part after # in its address; null for the first tab. Read when the report loads.</summary>
    public string? Tab
    {
        get => (string?)GetValue(TabProperty);
        set => SetValue(TabProperty, value);
    }

    private async Task ShowAsync()
    {
        _session = null;
        _address = null;
        var path = ReportPath;
        if (path is null || !File.Exists(path))
        {
            Browser.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            await EnsureReadyAsync();
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or COMException or IOException or UnauthorizedAccessException)
        {
            Browser.Visibility = Visibility.Collapsed;
            Missing.Visibility = Visibility.Visible;
            MissingText.Text = e is WebView2RuntimeNotFoundException
                ? "Không hiện được báo cáo trong cửa sổ này vì máy chưa có Microsoft Edge WebView2 Runtime. " +
                  "Bấm \"Mở bằng trình duyệt\" để xem báo cáo, hoặc cài WebView2 Runtime từ trang của Microsoft."
                : "Không hiện được báo cáo trong cửa sổ này. Bấm \"Mở bằng trình duyệt\" để xem. Chi tiết: " + e.Message;
            return;
        }

        Missing.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Visible;
        if (path != ReportPath) return;
        if (DataContext is DupesPage { Analysis: { } active })
        {
            _session = active;
            _address = $"https://report.dono.invalid/{Guid.NewGuid():N}/index.html";
        }
        Browser.CoreWebView2.Navigate((_address ?? new Uri(path).AbsoluteUri) + (Tab is { Length: > 0 } tab ? "#" + Uri.EscapeDataString(tab) : string.Empty));
    }

    private async Task EnsureReadyAsync()
    {
        if (_ready)
        {
            return;
        }

        // Its cache goes with Dọn Ổ's own data, not next to the program, which may sit in a folder the user cannot write.
        environment ??= CoreWebView2Environment.CreateAsync(
            userDataFolder: Path.Combine(ProductInfo.UserDataDirectory, "webview2"));
        await Browser.EnsureCoreWebView2Async(await environment);
        var core = Browser.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.WebMessageReceived += OnMessage;
        core.AddWebResourceRequestedFilter("https://report.dono.invalid/*", CoreWebView2WebResourceContext.Document);
        core.WebResourceRequested += (_, e) =>
        {
            if (_session == null || e.Request.Uri.Split('#')[0] != _address) return;
            var stream = new MemoryStream(Encoding.UTF8.GetBytes(_session.Html()));
            e.Response = core.Environment.CreateWebResourceResponse(stream, 200, "OK",
                "Content-Type: text/html; charset=UTF-8\r\nCache-Control: no-store");
        };
        core.NavigationStarting += (_, e) =>
        {
            if (_address != null && e.Uri.Split('#')[0] == _address) return;
            if (_address != null && Uri.TryCreate(e.Uri, UriKind.Absolute, out var link) && link.Host == "report.dono.invalid")
            {
                e.Cancel = true;
                if (ReportPath is { } path && _session?.DiskReport is { } disk &&
                    new Uri(new Uri(_address), disk) == link && Path.GetFileName(disk) == disk)
                {
                    var file = Path.Combine(Path.GetDirectoryName(path)!, Uri.UnescapeDataString(disk));
                    if (File.Exists(file)) Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                }
                return;
            }
            if (!IsLocalFile(e.Uri))
            {
                e.Cancel = true;
                OpenOutside(e.Uri);
            }
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (IsLocalFile(e.Uri))
            {
                core.Navigate(e.Uri);
            }
            else
            {
                OpenOutside(e.Uri);
            }
        };
        _ready = true;
    }

    private static bool IsLocalFile(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && (parsed.IsFile || parsed.Scheme is "about" or "data");

    /// <summary>Web links go to the default browser; anything else is not followed.</summary>
    private static void OpenOutside(string uri)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.Scheme is "http" or "https")
        {
            Process.Start(new ProcessStartInfo(parsed.AbsoluteUri) { UseShellExecute = true });
        }
    }
}
