// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core;

namespace DonO.Core.Tests;

/// <summary>Reports go to Documents\DonO unless the user names a place, with the time in their name so that they can be compared.</summary>
public sealed class ReportTargetTests : IDisposable
{
    private static readonly DateTimeOffset Time = new(new DateTime(2026, 12, 13, 14, 30, 5, DateTimeKind.Local));

    private readonly string _root = Path.Combine(Path.GetTempPath(), "DonO.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Stamp_SortsByName_InLocalTime()
    {
        Assert.Equal("2026-12-13_14-30-05", ReportTarget.Stamp(Time));
        Assert.Equal("2026-12-13_14-30-05", ReportTarget.Stamp(Time.ToUniversalTime()));
    }

    [Fact]
    public void NoPath_GoesToDocumentsDonO_WithTheTimeInTheName()
    {
        var target = ReportTarget.Resolve(null, Time);

        Assert.Equal(ProductInfo.ReportsDirectory, target.Folder);
        Assert.False(target.IsExactFile);
        Assert.Equal(Path.Combine(ProductInfo.ReportsDirectory, "o-dia_2026-12-13_14-30-05.html"), target.Main("o-dia", ".html"));
        Assert.Equal(Path.Combine(ProductInfo.ReportsDirectory, "o-dia_2026-12-13_14-30-05.html"), target.Related("o-dia", ".html"));
    }

    [Fact]
    public void ReportsDirectory_IsDonOInDocuments()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        Assert.Equal(Path.Combine(documents, ProductInfo.TechnicalName), ProductInfo.ReportsDirectory);
    }

    [Theory]
    [InlineData("BaoCao")]
    [InlineData(@"BaoCao\")]
    [InlineData("BaoCao/")]
    public void FolderFromTheUser_TakesThePlaceOfDocuments(string requested)
    {
        var full = Path.GetFullPath(Path.Combine(_root, requested));
        var target = ReportTarget.Resolve(full, Time);

        Assert.Equal(Path.Combine(_root, "BaoCao"), target.Folder);
        Assert.False(target.IsExactFile);
        Assert.Equal(Path.Combine(_root, "BaoCao", "trung-lap_2026-12-13_14-30-05.html"), target.Main("trung-lap", ".html"));
    }

    [Fact]
    public void ExistingFolder_WithADotInItsName_IsStillAFolder()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "Bao.Cao")).FullName;

        var target = ReportTarget.Resolve(folder, Time);

        Assert.Equal(folder, target.Folder);
        Assert.Equal(Path.Combine(folder, "o-dia_2026-12-13_14-30-05.html"), target.Main("o-dia", ".html"));
    }

    [Fact]
    public void FileFromTheUser_IsUsedAsItIs_AndNamesItsNeighbours()
    {
        var file = Path.Combine(_root, "ket-qua.htm");

        var target = ReportTarget.Resolve(file, Time);

        Assert.True(target.IsExactFile);
        Assert.Equal(_root, target.Folder);
        Assert.Equal(file, target.Main("trung-lap", ".html"));
        Assert.Equal(Path.Combine(_root, "ket-qua_o-dia.html"), target.Related("o-dia", ".html"));
    }

    [Fact]
    public void ExistingFile_WithoutExtension_IsAFile()
    {
        Directory.CreateDirectory(_root);
        var file = Path.Combine(_root, "ket-qua");
        File.WriteAllText(file, string.Empty);

        Assert.Equal(file, ReportTarget.Resolve(file, Time).Main("o-dia", ".html"));
    }

    [Fact]
    public void RelativePath_StartsFromTheCurrentFolder() =>
        Assert.Equal(Path.GetFullPath("o-dia.html"), ReportTarget.Resolve("o-dia.html", Time).Main("o-dia", ".html"));
}
