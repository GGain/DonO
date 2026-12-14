// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Analysis;
using DonO.DupScan.Indexing;
using DonO.DupScan.Reporting;

namespace DonO.DupScan.Tests;

/// <summary>
/// The suggestions to keep one folder and drop another are listed once, in the report model: the tab "Gợi ý giữ/bỏ" of the
/// page and the summary of the window and of the command line read the same list, so a closed window loses nothing.
/// </summary>
public sealed class SuggestionTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    [Fact]
    public void APairHeldWhole_IsSuggested_AndAPairToMergeIsNot()
    {
        Write("a", 1, 2, 3, 4);
        Write("b", 1, 2, 3);
        Write("c", 10, 11);
        Write("d", 10, 12);
        var model = Report(_tree.ScanAsUserData("a", "b", "c", "d"));

        var suggestion = Assert.Single(model.Suggestions);
        Assert.Equal(ReportSuggestion.Pair, suggestion.Kind);
        Assert.Equal(3 * 5000, suggestion.Bytes);
        Assert.Contains(model.FolderPairs, p => p.Keep is null);

        var summary = Assert.Single(DupScanner.Summarize(model, "bao-cao.html", "file-trung.csv").Suggestions);
        Assert.Equal(_tree.PathOf("a"), summary.Keep);
        Assert.Equal([_tree.PathOf("b")], summary.Remove);
        Assert.Equal(3 * 5000, summary.Bytes);
    }

    [Fact]
    public void GroupsAndPairs_AreListedTogether_LargestFirst()
    {
        Write("small", 1, 2);
        Write("small-copy", 1, 2);
        Write("big", 20, 21, 22, 23);
        Write("big-part", 20, 21, 22);
        var model = Report(_tree.ScanAsUserData("small", "small-copy", "big", "big-part"));

        Assert.Equal([(ReportSuggestion.Pair, 3 * 5000L), (ReportSuggestion.Group, 2 * 5000L)], model.Suggestions.Select(s => (s.Kind, s.Bytes)));

        var summary = DupScanner.Summarize(model, "bao-cao.html", "file-trung.csv").Suggestions;
        Assert.Equal([_tree.PathOf("big-part"), _tree.PathOf("small-copy")], summary.Select(s => Assert.Single(s.Remove)));
    }

    [Fact]
    public void ThePage_CarriesTheList()
    {
        Write("a", 1, 2, 3, 4);
        Write("b", 1, 2, 3);
        var model = Report(_tree.ScanAsUserData("a", "b"));
        var page = _tree.PathOf("bao-cao.html");

        ReportWriter.WriteHtml(model, page);

        var html = File.ReadAllText(page);
        Assert.Contains("\"suggestions\":[{\"kind\":\"pair\",\"index\":0,\"bytes\":15000}]", html, StringComparison.Ordinal);
        Assert.Contains("['goi-y', ", html, StringComparison.Ordinal);
        Assert.Equal("goi-y", DupScanner.SuggestionsTab);
    }

    private void Write(string folder, params int[] seeds)
    {
        foreach (var seed in seeds)
        {
            _tree.Write($@"{folder}\{seed}.bin", seed, 5000);
        }
    }

    private static ReportModel Report(FileIndex index)
    {
        var tree = new FolderTree(index);
        var duplicates = TempTree.FindDuplicates(index);
        var origins = GeneratedFiles.Classify(index, duplicates);
        var pairs = new FolderAnalyzer(index, tree, duplicates, origins).Analyze(minSharedBytes: 1);
        return ReportBuilder.Build(index, tree, duplicates, origins, pairs, [], git: null, [], 1);
    }
}
