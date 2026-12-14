// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Workflows.Tests;

/// <summary>After a restart the window offers the newest duplicate report again: the time in the names says which.</summary>
public sealed class LatestReportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("dono-reports-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void TheNewestDuplicateReport_IsFound_AndOtherFilesAreNot()
    {
        foreach (var name in new[]
                 {
                     "trung-lap_2026-12-13_23-59-59.html", "trung-lap_2026-12-14_00-16-51.html", "trung-lap_2026-12-14_00-16-51.csv",
                     "o-dia_2026-12-14_09-00-00.html", "so-sanh_2026-12-14_09-00-00.txt",
                 })
        {
            File.WriteAllText(Path.Combine(_folder, name), string.Empty);
        }

        Assert.Equal(Path.Combine(_folder, "trung-lap_2026-12-14_00-16-51.html"), Duplicates.LatestReport(_folder));
    }

    [Fact]
    public void NoReport_OrNoFolder_IsNull()
    {
        Assert.Null(Duplicates.LatestReport(_folder));
        Assert.Null(Duplicates.LatestReport(Path.Combine(_folder, "khong-co")));
    }
}
