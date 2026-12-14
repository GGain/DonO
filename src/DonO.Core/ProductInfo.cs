// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;

namespace DonO.Core;

/// <summary>Product identity shared by every component.</summary>
public static class ProductInfo
{
    /// <summary>Official name shown to users.</summary>
    public const string DisplayName = "Dọn Ổ";

    /// <summary>ASCII name used for executables, namespaces and data folders.</summary>
    public const string TechnicalName = "DonO";

    /// <summary>GUI executable.</summary>
    public const string GuiExecutable = "DonO.exe";

    /// <summary>CLI executable. Must differ from <see cref="GuiExecutable"/> case-insensitively.</summary>
    public const string CliExecutable = "dono-cli.exe";

    /// <summary>Informational version of the engine.</summary>
    public static string Version { get; } =
        typeof(ProductInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "0.0.0";

    /// <summary>SPDX identifier of the license. The full text ships as LICENSE.txt next to the executables.</summary>
    public const string LicenseId = "GPL-3.0-or-later";

    /// <summary>Official copy of the license text.</summary>
    public const string LicenseUrl = "https://www.gnu.org/licenses/gpl-3.0.html";

    /// <summary>Copyright line, taken from the assembly metadata (Directory.Build.props).</summary>
    public static string Copyright { get; } =
        typeof(ProductInfo).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty;

    /// <summary>
    /// The "Appropriate Legal Notices" of GPL-3.0 §0: the license, the right to redistribute and modify,
    /// the absence of warranty, and where to read the license. Shown by the GUI and by <c>dono-cli version</c>.
    /// </summary>
    public const string LicenseNotice =
        "Phần mềm tự do: bạn được phân phối lại và sửa đổi theo giấy phép GNU GPL phiên bản 3 hoặc mới hơn. " +
        "Không có bất kỳ bảo hành nào. Toàn văn giấy phép: LICENSE.txt hoặc " + LicenseUrl;

    /// <summary>%LOCALAPPDATA%\DonO: per-user data (rules, quarantine, journal, history, settings).</summary>
    public static string UserDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), TechnicalName);

    /// <summary>
    /// Documents\DonO: the reports the user opens, compares and keeps. Falls back to <see cref="UserDataDirectory"/>
    /// for a profile without a Documents folder.
    /// </summary>
    public static string ReportsDirectory =>
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) is { Length: > 0 } documents
            ? Path.Combine(documents, TechnicalName)
            : UserDataDirectory;

    /// <summary>%PROGRAMDATA%\DonO: machine data used by the elevated worker.</summary>
    public static string MachineDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), TechnicalName);
}
