// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core;

namespace DonO.Core.Tests;

public class ProductInfoTests
{
    [Fact]
    public void DisplayName_IsOfficialName() => Assert.Equal("Dọn Ổ", ProductInfo.DisplayName);

    [Fact]
    public void Executables_DoNotCollideOnCaseInsensitiveFileSystem() =>
        Assert.False(string.Equals(ProductInfo.GuiExecutable, ProductInfo.CliExecutable, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void DataDirectories_UseTechnicalName()
    {
        Assert.Equal(ProductInfo.TechnicalName, Path.GetFileName(ProductInfo.UserDataDirectory));
        Assert.Equal(ProductInfo.TechnicalName, Path.GetFileName(ProductInfo.MachineDataDirectory));
    }

    [Fact]
    public void LicenseNotice_NamesGplAndDisclaimsWarranty()
    {
        Assert.Equal("GPL-3.0-or-later", ProductInfo.LicenseId);
        Assert.Contains("GNU GPL", ProductInfo.LicenseNotice);
        Assert.Contains("bảo hành", ProductInfo.LicenseNotice);
        Assert.Contains(ProductInfo.LicenseUrl, ProductInfo.LicenseNotice);
    }

    [Fact]
    public void Copyright_ComesFromAssemblyMetadata() => Assert.Contains("Dọn Ổ contributors", ProductInfo.Copyright);
}
