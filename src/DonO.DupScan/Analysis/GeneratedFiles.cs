// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Indexing;

namespace DonO.DupScan.Analysis;

/// <summary>Where a file comes from. Only <see cref="User"/> files count as data; the others come back when the project is built again.</summary>
internal enum FileOrigin : byte
{
    /// <summary>Made or kept by a person. Includes whatever a build folder holds that a build does not make, such as trained models.</summary>
    User,

    /// <summary>Cache or intermediate file of a build tool or IDE.</summary>
    Cache,

    /// <summary>Program, library or debug symbols built from the sources. Builds of a shipped version may not come out byte for byte the same.</summary>
    BuildProduct,

    /// <summary>A file in a build output that also exists, with the same content, outside build folders.</summary>
    BuildCopy,
}

/// <summary>Decides the origin of every file, from the build zones that <see cref="BuildFolders.Mark"/> set (docs/dupscan/BUILD-FOLDERS.md).</summary>
internal static class GeneratedFiles
{
    private static readonly HashSet<string> CacheExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".obj", ".o", ".pch", ".ipch", ".idb", ".ilk", ".iobj", ".ipdb", ".tlog", ".lastbuildstate", ".unsuccessfulbuild",
        ".sbr", ".bsc", ".res", ".exp", ".pyc", ".pyo", ".class", ".dill", ".cache", ".crf", ".dep", ".d",
    };

    private static readonly HashSet<string> ProductExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".lib", ".a", ".so", ".dylib", ".pyd", ".pdb", ".winmd", ".pri", ".xbf", ".jar", ".war", ".aar", ".apk",
        ".aab", ".appx", ".msix", ".nupkg", ".snupkg", ".vsix", ".wasm", ".elf", ".axf", ".hex", ".ocx",
    };

    /// <summary>
    /// IntelliSense, designer and option files that Visual Studio keeps beside the solution or project file,
    /// and the C++ intermediates of projects that build into their own folder.
    /// </summary>
    private static readonly string[] VisualStudioFileSuffixes =
        [".sdf", ".opensdf", ".VC.db", ".VC.opendb", ".ncb", ".aps", ".suo", ".obj", ".pch", ".idb", ".ilk", ".sbr", ".bsc"];

    private static readonly HashSet<string> VisualStudioProjectExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sln", ".slnx", ".vcxproj", ".vcproj", ".dsw", ".dsp",
    };

    public static FileOrigin[] Classify(FileIndex index, Duplicates duplicates)
    {
        var besideVisualStudioProject = new bool[index.Dirs.Count];
        foreach (var file in index.Files)
        {
            besideVisualStudioProject[file.Dir] |= VisualStudioProjectExtensions.Contains(Path.GetExtension(file.Name));
        }

        var origins = new FileOrigin[index.Files.Count];
        for (var i = 0; i < origins.Length; i++)
        {
            var file = index.Files[i];
            var zone = index.Dirs[file.Dir].Zone;
            if ((zone & Zone.BuildCache) != 0)
            {
                origins[i] = FileOrigin.Cache;
            }
            else if ((zone & Zone.BuildOutput) != 0)
            {
                origins[i] = OriginInOutput(file.Name);
            }
            else if (besideVisualStudioProject[file.Dir] && VisualStudioFileSuffixes.Any(s => file.Name.EndsWith(s, StringComparison.OrdinalIgnoreCase)))
            {
                origins[i] = FileOrigin.Cache;
            }
        }

        MarkCopies(index, duplicates, origins);
        return origins;
    }

    internal static FileOrigin OriginInOutput(string name)
    {
        var extension = Path.GetExtension(name);
        if (CacheExtensions.Contains(extension))
        {
            return FileOrigin.Cache;
        }

        return ProductExtensions.Contains(extension) ? FileOrigin.BuildProduct : FileOrigin.User;
    }

    /// <summary>
    /// Builds copy pictures and settings of the project into their output. Such a copy goes; the original stays.
    /// A file found only in build outputs, like a model trained into bin, stays user data.
    /// </summary>
    private static void MarkCopies(FileIndex index, Duplicates duplicates, FileOrigin[] origins)
    {
        var hasOriginal = new bool[duplicates.Classes.Count];
        for (var i = 0; i < origins.Length; i++)
        {
            if (duplicates.ClassOf[i] is >= 0 and var c && (index.Dirs[index.Files[i].Dir].Zone & BuildFolders.Mask) == 0)
            {
                hasOriginal[c] = true;
            }
        }

        for (var i = 0; i < origins.Length; i++)
        {
            if (origins[i] == FileOrigin.User && duplicates.ClassOf[i] is >= 0 and var c && hasOriginal[c]
                && (index.Dirs[index.Files[i].Dir].Zone & Zone.BuildOutput) != 0)
            {
                origins[i] = FileOrigin.BuildCopy;
            }
        }
    }
}
