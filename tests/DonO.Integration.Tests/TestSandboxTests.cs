// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Integration.Tests;

public class TestSandboxTests
{
    [Fact]
    public void Sandbox_CreatesFilesAndCleansUp()
    {
        string root;
        using (var sandbox = new TestSandbox())
        {
            root = sandbox.Root;
            var file = sandbox.CreateFile(Path.Combine("AppData", "Local", "Tạm", "a.tmp"), sizeBytes: 16);
            Assert.Equal(16, new FileInfo(file).Length);
        }

        Assert.False(Directory.Exists(root));
    }
}
