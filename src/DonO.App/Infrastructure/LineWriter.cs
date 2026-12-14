// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO;
using System.Text;

namespace DonO.App.Infrastructure;

/// <summary>Turns what a run writes into whole lines, handed to <paramref name="line"/> one by one, from any thread.</summary>
public sealed class LineWriter(Action<string> line) : TextWriter
{
    private readonly StringBuilder _pending = new();
    private readonly Lock _lock = new();

    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value)
    {
        string? done = null;
        lock (_lock)
        {
            if (value == '\n')
            {
                done = _pending.ToString().TrimEnd('\r');
                _pending.Clear();
            }
            else
            {
                _pending.Append(value);
            }
        }

        if (done is not null)
        {
            line(done);
        }
    }

    public override void Write(string? value)
    {
        foreach (var c in value ?? string.Empty)
        {
            Write(c);
        }
    }

    public override void WriteLine(string? value)
    {
        Write(value);
        Write('\n');
    }
}
