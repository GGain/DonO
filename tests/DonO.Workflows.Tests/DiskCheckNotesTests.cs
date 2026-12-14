// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core;
using DonO.Core.Disks;

namespace DonO.Workflows.Tests;

/// <summary>
/// A history that cannot be read or written does not stop <c>dono-cli disks</c>: it says which file, why, and what to do,
/// and writes the reading nowhere else (docs/disks/DISK-HEALTH.md §7.1).
/// </summary>
public class DiskCheckNotesTests
{
    private const string File = @"C:\Users\Someone\AppData\Local\DonO\disks\history.jsonl";
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.FromHours(7));
    private static readonly DiskHealthReport Report = new(Now, Now.AddDays(-30), null, false, [], []) { HistoryPath = File };

    [Fact]
    public void Unreadable_SaysWhy_AndThatTheReadingWasNotSaved()
    {
        var problem = new FileProblem(FileProblemKind.NoAccess, "Access to the path is denied.");
        var notes = DiskCheck.HistoryNotes(Report with { HistoryReadProblem = problem, HistoryWriteProblem = problem }, save: true);

        var (warning, text) = notes[0];
        Assert.True(warning);
        Assert.Contains($"Không đọc được lịch sử ổ {File}: không có quyền.", text, StringComparison.Ordinal);
        Assert.Contains("chưa được lưu", text, StringComparison.Ordinal);
        Assert.Single(notes, n => n.Warning);
        Assert.Contains((false, "Chi tiết: Access to the path is denied."), notes);
        Assert.Contains(notes, n => n.Text.Contains("Controlled folder access", StringComparison.Ordinal));
    }

    [Fact]
    public void Unreadable_WithNoSave_DoesNotTalkAboutSaving()
    {
        var problem = new FileProblem(FileProblemKind.InUse, "being used by another process");
        var notes = DiskCheck.HistoryNotes(Report with { HistoryReadProblem = problem }, save: false);

        Assert.DoesNotContain("chưa được lưu", notes[0].Text, StringComparison.Ordinal);
        Assert.Contains(notes, n => n.Text.Contains("cửa sổ khác", StringComparison.Ordinal));
    }

    [Fact]
    public void Unwritable_SaysTheResultIsComplete()
    {
        var notes = DiskCheck.HistoryNotes(Report with { HistoryWriteProblem = new FileProblem(FileProblemKind.DiskFull, "There is not enough space") }, save: true);

        var (warning, text) = notes[0];
        Assert.True(warning);
        Assert.Equal($"Lần đọc này chưa được lưu vào lịch sử ổ {File}: ổ đầy. Kết quả lần này vẫn đầy đủ.", text);
    }

    [Fact]
    public void OtherError_ShowsTheSystemMessageAsTheReason()
    {
        var notes = DiskCheck.HistoryNotes(Report with { HistoryWriteProblem = new FileProblem(FileProblemKind.Other, "Data error (cyclic redundancy check).") }, save: true);

        Assert.Contains(": Data error (cyclic redundancy check).", notes[0].Text, StringComparison.Ordinal);
        Assert.Single(notes);
    }

    [Fact]
    public void NoProblem_TellsWhereTheHistoryIs()
    {
        Assert.Equal([(false, $"Lịch sử ổ: {File}")], DiskCheck.HistoryNotes(Report, save: true));
        Assert.Equal([(false, $"Lịch sử ổ: {File} (lần này không lưu)")], DiskCheck.HistoryNotes(Report, save: false));
    }
}
