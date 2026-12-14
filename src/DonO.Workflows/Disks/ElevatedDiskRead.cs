// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
using DonO.Core.Disks;
using DonO.Native;

namespace DonO.Workflows;

/// <summary>What came back from the elevated helper: the device answers, or why there are none.</summary>
/// <param name="Devices">The answers of every disk, or null.</param>
/// <param name="Declined">The user said no to the UAC prompt.</param>
/// <param name="Problem">Why the helper gave nothing, in plain words; null when it worked or was declined.</param>
public sealed record ElevatedRead(IReadOnlyList<PhysicalDiskData>? Devices, bool Declined, string? Problem);

/// <summary>
/// Reads SMART through ATA pass-through (behind SAS and RAID cards) from a normal, unelevated program (DESIGN §B9).
/// The running executable starts itself again elevated, with <see cref="WorkerFlag"/>; that helper sends the device
/// queries only and hands the raw answers back through a named pipe. Logs, history and reports stay in the normal process,
/// under the profile of the user who started it.
/// </summary>
public static class ElevatedDiskRead
{
    /// <summary>First argument of the helper.</summary>
    public const string WorkerFlag = "--worker";

    /// <summary>The only task the helper knows.</summary>
    public const string ReadDisks = "read-disks";

    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(3);

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The arguments of the helper for <paramref name="selection"/>.</summary>
    public static IReadOnlyList<string> Arguments(string pipe, DiskSelection selection) =>
        [WorkerFlag, ReadDisks, "--pipe", pipe, .. selection.Letters.Select(l => l + ":"), .. selection.Numbers.Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))];

    /// <summary>
    /// Starts the helper elevated (one UAC prompt), waits for its answer, and returns it. Never throws for the usual
    /// failures: a declined prompt, a helper that died or took too long.
    /// </summary>
    public static async Task<ElevatedRead> RunAsync(DiskSelection selection, CancellationToken cancellationToken)
    {
        var program = Environment.ProcessPath;
        if (program is null)
        {
            return new ElevatedRead(null, false, "không tìm thấy file chương trình để chạy với quyền quản trị");
        }

        var pipe = "DonO-" + Guid.NewGuid().ToString("N");
        using var server = CreateServer(pipe);
        Process? helper;
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            foreach (var argument in Arguments(pipe, selection))
            {
                start.ArgumentList.Add(argument);
            }

            helper = Process.Start(start);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            // ERROR_CANCELLED: "No" on the UAC prompt.
            return new ElevatedRead(null, true, null);
        }
        catch (Win32Exception e)
        {
            return new ElevatedRead(null, false, "không chạy được chương trình với quyền quản trị (" + e.Message + ")");
        }

        if (helper is null)
        {
            return new ElevatedRead(null, false, "không chạy được chương trình với quyền quản trị");
        }

        using (helper)
        {
            return await ReceiveAsync(server, helper.Id, helper.WaitForExitAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Waits for the helper to connect, checks it is the one started, and reads its answer.</summary>
    /// <param name="helperId">The process id of the helper: any other client is not listened to.</param>
    /// <param name="helperExit">Ends when the helper ends, so that a helper that dies is not waited for.</param>
    internal static async Task<ElevatedRead> ReceiveAsync(
        NamedPipeServerStream server, int helperId, Task helperExit, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Patience);
        try
        {
            var connected = server.WaitForConnectionAsync(timeout.Token);
            if (await Task.WhenAny(connected, helperExit).ConfigureAwait(false) != connected
                || !connected.IsCompletedSuccessfully)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return new ElevatedRead(null, false, timeout.IsCancellationRequested
                    ? "phần đọc với quyền quản trị không trả lời"
                    : "phần đọc với quyền quản trị dừng trước khi trả lời");
            }

            // The pipe name is not secret to other programs of this user: only the helper started here is listened to.
            if (PipeClient.ProcessId(server.SafePipeHandle) != helperId)
            {
                return new ElevatedRead(null, false, "một chương trình khác đã nối vào đường trao đổi, kết quả bị bỏ qua");
            }

            var devices = await JsonSerializer.DeserializeAsync<List<PhysicalDiskData>>(server, JsonOptions, timeout.Token).ConfigureAwait(false);
            return devices is null
                ? new ElevatedRead(null, false, "phần đọc với quyền quản trị không gửi kết quả")
                : new ElevatedRead(devices, false, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ElevatedRead(null, false, "phần đọc với quyền quản trị không trả lời");
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return new ElevatedRead(null, false, "phần đọc với quyền quản trị gửi kết quả không đọc được (" + e.Message + ")");
        }
    }

    /// <summary>
    /// The helper: reads the device answers and sends them to the pipe named in <paramref name="args"/>, then ends.
    /// It reads no file and writes none; it touches no profile.
    /// </summary>
    /// <param name="args">The arguments after <see cref="WorkerFlag"/>.</param>
    /// <returns>The exit code: 0 when the answer was sent, 2 for arguments it does not know, 1 otherwise.</returns>
    public static int Worker(string[] args) => Worker(args, selection => DiskInventory.ReadDevices(Environment.IsPrivilegedProcess, selection));

    internal static int Worker(string[] args, Func<DiskSelection, IReadOnlyList<PhysicalDiskData>> read)
    {
        if (args is not [ReadDisks, "--pipe", var pipe, .. var disks] || !pipe.StartsWith("DonO-", StringComparison.Ordinal)
            || !DiskSelection.TryParse(disks, out var selection, out _))
        {
            return 2;
        }

        try
        {
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out);
            client.Connect((int)TimeSpan.FromSeconds(30).TotalMilliseconds);
            var devices = read(selection);
            JsonSerializer.Serialize(client, devices, JsonOptions);
            client.Flush();
            client.WaitForPipeDrain();
            return 0;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    /// <summary>
    /// The pipe the helper answers on. Only this user and an elevated administrator (the helper may run under another
    /// administrator account, after "over the shoulder" UAC) may open it, and only one client at a time.
    /// </summary>
    internal static NamedPipeServerStream CreateServer(string name)
    {
        var security = new PipeSecurity();
        var user = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("No user SID.");
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);
    }
}
