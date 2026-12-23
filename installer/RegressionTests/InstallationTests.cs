using System.IO.Compression;
using Installer.Core;
using Xunit;

public sealed class InstallationTests : IDisposable
{
    private readonly string _sandbox = Directory.CreateTempSubdirectory("hitapex-tests-").FullName;
    private string Root => Path.Combine(_sandbox, "HITAPEX");
    private string Main => Path.Combine(Root, "HITAPEX.exe");
    private string Self => Path.Combine(Root, "uninstall.exe");

    public void Dispose() => Directory.Delete(_sandbox, recursive: true);

    internal static MemoryStream Package(params string[] names)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in names)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("test package");
            }
        }
        stream.Position = 0;
        return stream;
    }

    private async Task<InstallManifest> Install(BackupManager? upgrade = null)
    {
        using var zip = Package("HITAPEX.exe", "uninstall.exe", "Assets/Icons/one.png");
        var manifest = InstallManifest.FromPackage(zip);
        var result = await FileInstaller.InstallAsync(zip, Root, null, default, upgrade);
        Assert.True(result.Success, result.Error);
        return manifest;
    }

    [Fact]
    public void NewAndEmptyTargetsAcceptedButUnrelatedDirectoriesRejected()
    {
        Assert.True(PathValidator.Validate(Root, 0, null).IsValid);
        Directory.CreateDirectory(Root);
        Assert.True(PathValidator.Validate(Root, 0, null).IsValid);
        File.WriteAllText(Path.Combine(Root, "user.txt"), "mine");
        Assert.False(PathValidator.Validate(Root, 0, null).IsValid);
        File.WriteAllText(Main, "unregistered");
        Assert.False(PathValidator.Validate(Root, 0, _sandbox).IsValid);
        Assert.True(PathValidator.Validate(Root, 0, Root).IsValid);
        Assert.False(PathValidator.Validate(Path.GetPathRoot(Root)!, 0, null).IsValid);
        Assert.False(PathValidator.IsSafeUninstallTarget(Root, _sandbox, out _));
        Assert.False(PathValidator.IsSafeUninstallTarget(Root, null, out _));
    }

    [Theory]
    [InlineData("../other.txt")]
    [InlineData("Assets/../other.txt")]
    [InlineData("file:stream")]
    [InlineData("C:/other.txt")]
    [InlineData("/outside")]
    [InlineData("HITAPEX.EXE")]
    public void RejectUnsafeOrDuplicateNames(string name)
    {
        using var zip = Package("HITAPEX.exe", "uninstall.exe", name);
        Assert.Throws<InvalidDataException>(() => InstallManifest.FromPackage(zip));
    }

    [Fact]
    public async Task CleanInstallUninstallsCompletely()
    {
        var manifest = await Install();
        Assert.True(manifest.RemoveFiles(Root, false));
        Assert.False(Directory.Exists(Root));
    }

    [Fact]
    public async Task KeepUnlistedFilesIncludingNestedAndDeferredRemoval()
    {
        var manifest = await Install();
        var extra = Path.Combine(Root, "Assets", "Icons", "user.png");
        var personal = Path.Combine(Root, "user.txt");
        File.WriteAllText(extra, "image");
        File.WriteAllText(personal, "text");
        Assert.True(manifest.RemoveFiles(Root, true));
        Assert.False(File.Exists(Main));
        Assert.True(File.Exists(Self));
        Assert.True(SelfRemoval.IsUninstallerPath(Root, Self));
        Assert.False(SelfRemoval.IsUninstallerPath(Root, personal));
        Assert.False(SelfRemoval.IsUninstallerPath(Root, Path.Combine(_sandbox, "uninstall.exe")));
        File.Delete(Self);
        InstallManifest.RemoveEmptyDirectories(Root, [InstallManifest.Uninstaller]);
        Assert.Equal("image", File.ReadAllText(extra));
        Assert.Equal("text", File.ReadAllText(personal));
    }

    [Fact]
    public async Task UpgradeAndUninstallKeepUnrelatedFiles()
    {
        var previous = await Install();
        var extra = Path.Combine(Root, "readme.txt");
        File.WriteAllText(extra, "mine");
        var backup = BackupManager.MoveOwnedFiles(Root, previous, previous);
        var current = await Install(backup);
        backup.Commit();
        Assert.True(current.RemoveFiles(Root, false));
        Assert.Equal("mine", File.ReadAllText(extra));
    }

    [Fact]
    public async Task LegacyMigrationPreservesBackupAndExtras()
    {
        var current = await Install();
        File.WriteAllText(Main, "legacy");
        var extra = Path.Combine(Root, "user.ini");
        File.WriteAllText(extra, "retained");
        var backup = BackupManager.MoveOwnedFiles(Root, current, null);
        await Install(backup);
        backup.Commit();
        var previous = Assert.Single(Directory.GetDirectories(_sandbox, "HITAPEX.legacy-*"));
        Assert.Equal("legacy", File.ReadAllText(Path.Combine(previous, "HITAPEX.exe")));
        Assert.Equal("retained", File.ReadAllText(extra));
    }

    [Fact]
    public async Task CollisionDoesNotOverwriteUserFileAndRollbackWorks()
    {
        var previous = await Install();
        var extra = Path.Combine(Root, "user.ini");
        File.WriteAllText(extra, "mine");
        using var package = Package("HITAPEX.exe", "uninstall.exe", "user.ini");
        var backup = BackupManager.MoveOwnedFiles(Root, InstallManifest.FromPackage(package), previous);
        var result = await FileInstaller.InstallAsync(package, Root, null, default, backup);
        Assert.False(result.Success);
        Assert.Equal("mine", File.ReadAllText(extra));
        Assert.True(backup.Restore());
        Assert.True(File.Exists(Main) && File.Exists(Self));
    }

    [Fact]
    public async Task RejectNonemptyFolderEvenIfItChangedAfterValidation()
    {
        Assert.True(PathValidator.Validate(Root, 0, null).IsValid);
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "sentinel"), "keep");
        using var package = Package("HITAPEX.exe", "uninstall.exe");
        var result = await FileInstaller.InstallAsync(package, Root, null, default);
        Assert.Equal("Setup.ErrNotEmpty", result.Error);
        Assert.False(File.Exists(Main));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(Root, "sentinel")));
    }

    [Fact]
    public void ManifestMustMatchDirectoryAndRequiredEntries()
    {
        string[] names = [Root, "HITAPEX.exe", "uninstall.exe"];
        Assert.NotNull(RegistryHelper.DecodeManifest(Root, names));
        Assert.Null(RegistryHelper.DecodeManifest(Root, null));
        Assert.Throws<InvalidDataException>(() => RegistryHelper.DecodeManifest(_sandbox, names));
        Assert.Throws<InvalidDataException>(() => RegistryHelper.DecodeManifest(Root, names[..2]));
        Assert.Throws<InvalidDataException>(() => RegistryHelper.DecodeManifest(Root, "invalid"));
    }

    [Fact]
    public async Task MissingProductFilesAreSafeOnRetry()
    {
        var manifest = await Install();
        File.Delete(Main);
        Assert.True(manifest.RemoveFiles(Root, false));
        Assert.False(Directory.Exists(Root));
    }

    [Fact]
    public async Task CancellationPreservesOriginalContents()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Main, "mine");
        using var zip = Package("uninstall.exe");
        var result = await FileInstaller.InstallAsync(zip, Root, null, new CancellationToken(true));
        Assert.True(result.Cancelled);
        Assert.Equal("mine", File.ReadAllText(Main));
        Assert.False(File.Exists(Self));
    }
}
