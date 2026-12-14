// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Win32.SafeHandles;
using Windows.Win32;

namespace DonO.Native;

/// <summary>Who is at the other end of a named pipe.</summary>
public static class PipeClient
{
    /// <summary>The process id of the client connected to a server pipe, or null when Windows cannot tell.</summary>
    public static int? ProcessId(SafePipeHandle server) =>
        PInvoke.GetNamedPipeClientProcessId(server, out var id) ? (int)id : null;
}
