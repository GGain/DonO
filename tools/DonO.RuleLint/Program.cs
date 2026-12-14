// SPDX-License-Identifier: GPL-3.0-or-later

// Usage: dono-rulelint <rules-directory>
// Lint checks are listed in docs/RULES.md §13. Not implemented yet.

var rulesDirectory = args.Length > 0 ? args[0] : "rules";
if (!Directory.Exists(rulesDirectory))
{
    Console.Error.WriteLine($"Rules directory not found: {rulesDirectory}");
    return 2;
}

Console.WriteLine($"dono-rulelint: no checks implemented yet ({rulesDirectory}).");
return 0;
