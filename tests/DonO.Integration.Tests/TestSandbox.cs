// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Integration.Tests;

/// <summary>
/// A throw-away directory under %TEMP% where integration tests build fake trees
/// (junction traps, locked files, long paths...). Removed on dispose.
/// </summary>
public sealed class TestSandbox : IDisposable
{
    public TestSandbox()
    {
        Root = Path.Combine(Path.GetTempPath(), "DonO.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string CreateFile(string relativePath, int sizeBytes = 0)
    {
        var fullPath = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllBytes(fullPath, new byte[sizeBytes]);
        return fullPath;
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
