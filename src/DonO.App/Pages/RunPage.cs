// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using DonO.App.Infrastructure;
using DonO.Core;
using DonO.Core.Disks;
using DonO.DupScan;
using DonO.Native;
using DonO.Workflows;
using Microsoft.Win32;

namespace DonO.App.Pages;

public enum NoteKind
{
    Info,
    Good,
    Warning,
    Error,
}

/// <summary>A line said to the user after or during a run.</summary>
public sealed record Note(NoteKind Kind, string Text)
{
    public string Mark => Kind switch
    {
        NoteKind.Error => "✖",
        NoteKind.Warning => "!",
        NoteKind.Good => "✓",
        _ => "i",
    };

    public override string ToString() => Text;
}

/// <summary>
/// A screen that runs one long task at a time: the Run and Cancel buttons, the progress, what to tell afterwards,
/// and the report to show. The work runs off the window's thread, so the window never stops answering (NFR-02).
/// </summary>
public abstract class RunPage : Observable, IRunning
{
    private const int MaxLogLines = 2000;

    private CancellationTokenSource? _cancel;
    private bool _isRunning;
    private MascotActivity _activity;

    public MascotActivity Activity
    {
        get => _activity;
        protected set => Set(ref _activity, value);
    }
    private string _status = string.Empty;
    private string? _reportPath;
    private string? _reportTab;
    private bool _reportKept;
    private bool _elevatedSmart;
    private Task _finished = Task.CompletedTask;

    protected RunPage()
    {
        RunCommand = new Command(() => _ = StartAsync(), () => !IsRunning);
        CancelCommand = new Command(Cancel, () => IsRunning && _cancel is { IsCancellationRequested: false });
        OpenInBrowser = new Command(() => Open(ReportPath!), () => ReportPath is not null && File.Exists(ReportPath));
        OpenReportFolder = new Command(ShowReportInFolder, () => ReportKept && ReportPath is not null);
    }

    public Command RunCommand { get; }

    public Command CancelCommand { get; }

    public Command OpenInBrowser { get; }

    public Command OpenReportFolder { get; }

    /// <summary>Messages of the run, oldest first.</summary>
    public ObservableCollection<string> Log { get; } = [];

    /// <summary>What the user should know about the result, most important first.</summary>
    public ObservableCollection<Note> Notes { get; } = [];

    public bool IsRunning
    {
        get => _isRunning;
        private set => Set(ref _isRunning, value);
    }

    /// <summary>The step under way, or the last periodic status.</summary>
    public string Status
    {
        get => _status;
        protected set => Set(ref _status, value);
    }

    /// <summary>The report shown in the window, or null.</summary>
    public string? ReportPath
    {
        get => _reportPath;
        protected set => Set(ref _reportPath, value);
    }

    /// <summary>The tab of the report to open first (the part after # in its address), or null for the first. Set before <see cref="ReportPath"/>.</summary>
    public string? ReportTab
    {
        get => _reportTab;
        protected set => Set(ref _reportTab, value);
    }

    /// <summary>The report is a file the user keeps, not a temporary one deleted on closing.</summary>
    public bool ReportKept
    {
        get => _reportKept;
        protected set => Set(ref _reportKept, value);
    }

    /// <summary>Read SMART behind SAS and RAID cards too, through a helper started with administrator rights.</summary>
    public bool ElevatedSmart
    {
        get => _elevatedSmart;
        set => Set(ref _elevatedSmart, value);
    }

    /// <summary>Dọn Ổ itself was started as administrator: SMART is read everywhere without asking.</summary>
    public static bool IsElevated => Environment.IsPrivilegedProcess;

    public Task Finished => _finished;

    public void Cancel()
    {
        if (_cancel is { IsCancellationRequested: false } cancel)
        {
            cancel.Cancel();
            Status = "Đang dừng...";
        }
    }

    /// <summary>The work of the screen. Throws <see cref="OperationCanceledException"/> when cancelled.</summary>
    protected abstract Task RunAsync(CancellationToken cancellationToken);

    /// <summary>Clears what the last run left on the screen.</summary>
    protected virtual void Reset()
    {
        Log.Clear();
        Notes.Clear();
        ReportPath = null;
        ReportTab = null;
        ReportKept = false;
    }

    protected void Note(NoteKind kind, string text) => Notes.Add(new Note(kind, text));

    /// <summary>A progress log whose messages and periodic status reach the screen from any thread.</summary>
    protected ProgressLog NewProgress()
    {
        var dispatcher = Application.Current.Dispatcher;
        var writer = new LineWriter(line => dispatcher.BeginInvoke(() =>
        {
            Log.Add(line);
            if (Log.Count > MaxLogLines)
            {
                Log.RemoveAt(0);
            }

            Status = line;
        }));
        return new ProgressLog(writer, interactive: true, status => dispatcher.BeginInvoke(() => Status = status));
    }

    /// <summary>
    /// The device answers read with administrator rights when asked for and not already elevated, or null to read them
    /// in this process. A declined prompt or a failed helper is said, and the check goes on without it.
    /// </summary>
    protected async Task<IReadOnlyList<PhysicalDiskData>?> ElevatedDevicesAsync(DiskSelection selection, CancellationToken cancellationToken)
    {
        if (!ElevatedSmart || IsElevated)
        {
            return null;
        }

        Status = "Chờ bạn cho phép quyền quản trị (hộp thoại của Windows)...";
        var read = await ElevatedDiskRead.RunAsync(selection, cancellationToken);
        if (read.Declined)
        {
            Note(NoteKind.Warning, "Bạn đã không cho phép quyền quản trị, nên ổ sau card SAS/RAID chưa đọc được SMART. Các phần khác vẫn được kiểm tra.");
        }
        else if (read.Problem is { } problem)
        {
            Note(NoteKind.Warning, $"Không đọc được SMART với quyền quản trị: {problem}. Đã kiểm tra ở quyền thường.");
        }

        return read.Devices;
    }

    /// <summary>A folder chosen in the Windows dialog, or null.</summary>
    protected static string? PickFolder(string title, string? start)
    {
        var dialog = new OpenFolderDialog { Title = title };
        if (start is { Length: > 0 } && Directory.Exists(start))
        {
            dialog.InitialDirectory = start;
        }

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    /// <summary>A file chosen in the Windows dialog; it need not exist yet. Null when cancelled.</summary>
    protected static string? PickFile(string title, string? current, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, CheckFileExists = false, Filter = filter };
        if (current is { Length: > 0 } && Path.GetDirectoryName(current) is { } folder && Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
            dialog.FileName = Path.GetFileName(current);
        }

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    protected static bool Confirm(string question) =>
        MessageBox.Show(Application.Current.MainWindow, question, "Dọn Ổ", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            == MessageBoxResult.Yes;

    /// <summary>The full path of what the user typed, or null with an error note when it is not a path.</summary>
    protected string? FullPath(string? typed, string what)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(typed.Trim());
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            Note(NoteKind.Error, $"{what} không phải một đường dẫn dùng được: {typed}");
            return null;
        }
    }

    /// <summary>Says a file problem in words: the cause, then the details and what to do.</summary>
    protected void Problem(string headline, Exception e)
    {
        var problem = FileProblem.From(e);
        Note(NoteKind.Error, $"{headline}: {FileProblemText.Reason(problem)}.");
        foreach (var line in FileProblemText.Advice(problem))
        {
            Note(NoteKind.Info, line);
        }
    }

    private async Task StartAsync()
    {
        Reset();
        _cancel = new CancellationTokenSource();
        Activity = MascotActivity.Scan;
        IsRunning = true;
        var done = new TaskCompletionSource();
        _finished = done.Task;
        try
        {
            await RunAsync(_cancel.Token);
        }
        catch (OperationCanceledException)
        {
            Note(NoteKind.Warning, CancelledText);
        }
        finally
        {
            Activity = MascotActivity.Idle;
            IsRunning = false;
            Status = string.Empty;
            _cancel.Dispose();
            _cancel = null;
            done.SetResult();
            CommandManagerRefresh();
        }
    }

    /// <summary>What is said after Cancel.</summary>
    protected virtual string CancelledText => "Đã hủy.";

    private void ShowReportInFolder()
    {
        if (ReportPath is { } path && File.Exists(path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select,", path } });
        }
    }

    private static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    private static void CommandManagerRefresh() => System.Windows.Input.CommandManager.InvalidateRequerySuggested();
}
