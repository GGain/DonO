// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text.RegularExpressions;

namespace DonO.DupScan.Indexing;

internal sealed class ScanRules
{
    private readonly List<(bool Folder, bool Exclude, bool Path, Regex Pattern, string Label)> _rules = [];
    public bool Active => _rules.Count != 0;

    public static ScanRules Read(string? file, IEnumerable<string>? extra = null)
    {
        var result = new ScanRules();
        string section = "";
        int line = 0;
        foreach (var input in (string.IsNullOrWhiteSpace(file) ? Enumerable.Empty<string>() : File.ReadLines(file)).Concat(extra ?? []))
        {
            line++;
            var text = input.Trim();
            if (text.Length == 0 || text.StartsWith('#')) continue;
            if (text.StartsWith('[') && text.EndsWith(']'))
            {
                section = text[1..^1].ToLowerInvariant();
                if (section is "exclude-folder" or "exclude-file" or "ignore-folder" or "ignore-file") continue;
                throw new ArgumentException($"Dòng {line}: nhóm quy tắc không hợp lệ.");
            }
            if (section.Length == 0) throw new ArgumentException($"Dòng {line}: thiếu tên nhóm quy tắc.");
            bool raw = text.StartsWith("regex:", StringComparison.OrdinalIgnoreCase);
            var value = raw ? text[6..] : text.Replace('\\','/').TrimEnd('/');
            if (value.Length == 0) throw new ArgumentException($"Dòng {line}: mẫu trống.");
            bool path = value.Contains('/');
            var expression = raw ? value : (path && !value.Contains(':') ? "(?:^|/)" : "^") +
                Regex.Escape(value).Replace(@"\*\*/", "(?:.*/)?").Replace(@"\*\*", ".*")
                    .Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]") + "$";
            try
            {
                var regex = new Regex(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
                result._rules.Add((section.EndsWith("folder", StringComparison.Ordinal), section.StartsWith("exclude", StringComparison.Ordinal),
                    path, regex, $"[{section}] {text}"));
            }
            catch (ArgumentException e) { throw new ArgumentException($"Dòng {line}: {e.Message}", e); }
        }
        return result;
    }

    public string? Match(string path, bool folder, bool exclude)
    {
        foreach (var rule in _rules)
        {
            if (rule.Folder != folder || rule.Exclude != exclude) continue;
            try
            {
                if (rule.Pattern.IsMatch(rule.Path ? path.Replace('\\','/') : System.IO.Path.GetFileName(path))) return rule.Label;
            }
            catch (RegexMatchTimeoutException e) { throw new ArgumentException($"Quy tắc quá chậm: {rule.Label}", e); }
        }
        return null;
    }
}

internal record RuleHit(string Path, string Rule, long? Bytes, int File = -1);
