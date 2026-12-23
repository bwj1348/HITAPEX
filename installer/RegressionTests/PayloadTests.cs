using Installer.Core;
using System.Security.Cryptography;
using Xunit;

public class PayloadTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SidecarRequiresExplicitDebugBuildAndOptIn(bool optIn)
    {
        var directory = Directory.CreateTempSubdirectory("hitapex-payload-");
        try
        {
            var file = Path.Combine(directory.FullName, "payload.zip");
            File.WriteAllText(file, "fixture");
            using var stream = PayloadReader.OpenPackage(Path.Combine(directory.FullName, "Setup.exe"), optIn);
#if DEBUG
            Assert.Equal(optIn, stream != null);
#else
            Assert.Null(stream);
#endif
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ValidArchiveVerifiesButCorruptedOrMissingDigestFails()
    {
        using var package = InstallationTests.Package("HITAPEX.exe", "uninstall.exe");
        var expected = Convert.ToHexString(SHA256.HashData(package.ToArray()));
        Assert.True(PayloadReader.Verify(package, expected));
        package.Position = 0;
        package.WriteByte(0);
        package.Position = 0;
        Assert.False(PayloadReader.Verify(package, expected));
        Assert.False(PayloadReader.Verify(package, ""));
    }

    [Theory]
    [InlineData("HITAPEX.exe")]
    [InlineData("uninstall.exe")]
    public void IncompleteArchiveRejectedBeforeInstall(string onlyFile)
    {
        using var package = InstallationTests.Package(onlyFile);
        Assert.Throws<InvalidDataException>(() => InstallManifest.FromPackage(package));
    }

    [Fact]
    public void EmptyExecutableRejected()
    {
        using var zip = InstallationTests.Package("HITAPEX.exe");
        using (var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Update, true))
            archive.CreateEntry("uninstall.exe");
        Assert.Throws<InvalidDataException>(() => InstallManifest.FromPackage(zip));
    }
}
