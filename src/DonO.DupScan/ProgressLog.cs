// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;

namespace DonO.DupScan;

/// <summary>
/// Prints timestamped progress lines, and a status asked for periodically while a step runs: every 2 s on a console,
/// every 15 s when redirected to a file. A window shows the periodic status in one place (<paramref name="status"/>)
/// instead of adding a line every time.
/// </summary>
/// <param name="status">Receives the periodic status, or null to write it as a message like any other.</param>
public sealed class ProgressLog(TextWriter output, bool interactive, Action<string>? status = null)
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Lock _lock = new();

    public static ProgressLog Silent { get; } = new(TextWriter.Null, interactive: false);

    internal long ElapsedMs => _clock.ElapsedMilliseconds;

    public void Write(string message)
    {
        lock (_lock)
        {
            output.WriteLine($"[{_clock.Elapsed:hh\\:mm\\:ss}] {message}");
            output.Flush();
        }
    }

    /// <summary>Reports <paramref name="status"/> periodically until disposed, then once more as a message.</summary>
    public IDisposable Track(Func<string> status)
    {
        var interval = TimeSpan.FromSeconds(interactive ? 2 : 15);
        return new Tracker(this, status, interval);
    }

    private void Tick(string message)
    {
        if (status is null)
        {
            Write(message);
        }
        else
        {
            status($"[{_clock.Elapsed:hh\\:mm\\:ss}] {message}");
        }
    }

    private sealed class Tracker : IDisposable
    {
        private readonly ProgressLog _log;
        private readonly Func<string> _status;
        private readonly Timer _timer;

        public Tracker(ProgressLog log, Func<string> status, TimeSpan interval)
        {
            (_log, _status) = (log, status);
            _timer = new Timer(_ => _log.Tick(_status()), null, interval, interval);
        }

        public void Dispose()
        {
            _timer.Dispose();
            _log.Write(_status());
        }
    }
}
