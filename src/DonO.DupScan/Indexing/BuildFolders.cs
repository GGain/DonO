// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.DupScan.Indexing;

internal enum BuildEvidence : byte
{
    /// <summary>Only a build tool or IDE uses this folder name.</summary>
    ToolName,

    /// <summary>The folder holds a file that a build tool writes into the folder it builds in.</summary>
    FileInside,

    /// <summary>A project file lies beside the folder.</summary>
    ProjectFileBeside,
}

/// <summary>
/// Marks the folders that build tools and IDEs fill (docs/dupscan/BUILD-FOLDERS.md).
/// Names such as bin, obj or Release also hold user data (3D models, photos), so they only count beside a project file,
/// as in the project artifacts of RULES.md §10.
/// </summary>
internal static class BuildFolders
{
    public const Zone Mask = Zone.BuildCache | Zone.BuildOutput;

    /// <summary>Caches that only a tool creates, wherever they are.</summary>
    private static readonly HashSet<string> CacheNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".vs", "ipch", "__pycache__", "CMakeFiles", ".pytest_cache", ".mypy_cache", ".ruff_cache", ".dart_tool", ".angular",
        ".next", ".nuxt", ".parcel-cache", ".turbo", ".sass-cache", ".cxx", ".externalNativeBuild", "_ReSharper.Caches",
    };

    /// <summary>Caches whose name people use too: libraries of 3D models are full of folders called obj.</summary>
    private static readonly HashSet<string> CacheNamesBesideProject = new(StringComparer.OrdinalIgnoreCase)
    {
        "obj", "Intermediate", "DerivedDataCache",
    };

    private static readonly HashSet<string> OutputNamesBesideProject = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "build", "out", "dist", "target", "Debug", "Release", "RelWithDebInfo", "MinSizeRel",
        "x64", "x86", "Win32", "ARM64", "Objects", "Listings",
    };

    /// <summary>Files that a tool writes into the folder it works in, whatever the folder is called.</summary>
    private static readonly Dictionary<string, Zone> Signatures = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CMakeCache.txt"] = Zone.BuildOutput,
        ["build.ninja"] = Zone.BuildOutput,
        ["CACHEDIR.TAG"] = Zone.BuildOutput,

        // A Python virtual environment: packages that pip installs again.
        ["pyvenv.cfg"] = Zone.Dependencies,
    };

    private static readonly HashSet<string> ProjectFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CMakeLists.txt", "Makefile", "GNUmakefile", "meson.build", "SConstruct", "package.json", "pubspec.yaml", "pom.xml",
        "build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts", "build.xml", "setup.py", "pyproject.toml",
        "Cargo.toml", "go.mod", "composer.json", "Directory.Build.props",
    };

    private static readonly HashSet<string> ProjectExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sln", ".slnx", ".csproj", ".vbproj", ".fsproj", ".vcxproj", ".vcproj", ".dsp", ".dsw", ".pro", ".uvprojx", ".uvproj",
        ".ewp", ".cbp", ".uproject",
    };

    /// <summary>
    /// NuGet restores the packages of a solution into the packages folder beside it.
    /// Beside any other project file, packages is source: Flutter and Node monorepos keep their own packages there.
    /// </summary>
    private const string NuGetPackages = "packages";

    private static readonly HashSet<string> SolutionExtensions = new(StringComparer.OrdinalIgnoreCase) { ".sln", ".slnx" };

    /// <summary>
    /// Sets the build zones of every folder again, from the files the index holds.
    /// Runs after the walk, because a folder's own files are only known once it was read.
    /// </summary>
    public static void Mark(FileIndex index)
    {
        var holdsProject = new bool[index.Dirs.Count];
        var holdsSolution = new bool[index.Dirs.Count];
        var signature = new Zone[index.Dirs.Count];
        var msBuildOutputs = new List<int>();
        foreach (var file in index.Files)
        {
            holdsProject[file.Dir] |= IsProjectFile(file.Name);
            holdsSolution[file.Dir] |= SolutionExtensions.Contains(Path.GetExtension(file.Name));
            signature[file.Dir] |= Signatures.GetValueOrDefault(file.Name);
            if (IsMsBuildLog(file.Name) && index.Dirs[file.Dir].Parent is >= 0 and var output)
            {
                msBuildOutputs.Add(output);
            }
        }

        // Some projects build into their own folder: the sources lie there too, so it stays a project folder.
        foreach (var output in msBuildOutputs.Where(o => !holdsProject[o]))
        {
            signature[output] |= Zone.BuildOutput;
        }

        // Parents come before their children, so a parent's zone is final when its children inherit it.
        for (var i = 0; i < index.Dirs.Count; i++)
        {
            var dir = index.Dirs[i];
            var zone = (dir.Zone & ~Mask) | signature[i] | ZoneOfName(dir.Name, dir.Parent >= 0 && holdsProject[dir.Parent]);
            if (dir.Parent >= 0 && holdsSolution[dir.Parent] && dir.Name.Equals(NuGetPackages, StringComparison.OrdinalIgnoreCase))
            {
                zone |= Zone.Dependencies;
            }

            if (dir.Parent >= 0)
            {
                zone |= index.Dirs[dir.Parent].Zone & (Mask | Zone.Dependencies);
            }

            index.Dirs[i] = dir with { Zone = zone };
        }
    }

    internal static Zone ZoneOfName(string name, bool besideProject)
    {
        if (CacheNames.Contains(name))
        {
            return Zone.BuildCache;
        }

        if (!besideProject)
        {
            return Zone.None;
        }

        if (CacheNamesBesideProject.Contains(name))
        {
            return Zone.BuildCache;
        }

        return OutputNamesBesideProject.Contains(name) ? Zone.BuildOutput : Zone.None;
    }

    internal static bool IsProjectFile(string name) =>
        ProjectFileNames.Contains(name) || ProjectExtensions.Contains(Path.GetExtension(name));

    /// <summary>MSBuild keeps X.tlog\X.lastbuildstate in the intermediate folder of every C++ project, whatever that folder is called.</summary>
    private static bool IsMsBuildLog(string name) => name.EndsWith(".lastbuildstate", StringComparison.OrdinalIgnoreCase);

    /// <summary>Why <see cref="Mark"/> took a folder for a build folder, and the name or file that decided it.</summary>
    public static (BuildEvidence Evidence, string Detail) Explain(
        string name, IEnumerable<string> filesInside, IEnumerable<string> foldersInside, IEnumerable<string> filesBeside)
    {
        if (CacheNames.Contains(name))
        {
            return (BuildEvidence.ToolName, name);
        }

        if (filesInside.FirstOrDefault(Signatures.ContainsKey) is { } signature)
        {
            return (BuildEvidence.FileInside, signature);
        }

        return foldersInside.FirstOrDefault(f => f.EndsWith(".tlog", StringComparison.OrdinalIgnoreCase)) is { } log
            ? (BuildEvidence.FileInside, log)
            : (BuildEvidence.ProjectFileBeside, filesBeside.FirstOrDefault(IsProjectFile) ?? string.Empty);
    }
}
