using System.Text.Json;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager.Tests;

public sealed class KitMaintenanceTests
{
    [Fact]
    public async Task WindowsBackupAndRollbackHandoffsAreScopedAndChecked()
    {
        if (!OperatingSystem.IsWindows()) return;
        var tmp = Directory.CreateTempSubdirectory("RMS kit ");
        try
        {
            var root = Path.Combine(tmp.FullName, "RMS");
            var scripts = Directory.CreateDirectory(Path.Combine(root, "scripts")).FullName;
            var records = new ProductionRecords(root);
            var kit = new KitMaintenance(root, records);
            Directory.CreateDirectory(records.Logs);
            File.WriteAllText(Path.Combine(root, ".env"), "RMS_VERSION=1.0.26");
            var backup = Directory.CreateDirectory(Path.Combine(records.Backups, "2026-12-27_10-11-12-123")).FullName;
            foreach (var name in new[] { "database.dump", "uploads.tar.gz", "images.txt" })
                File.WriteAllText(Path.Combine(backup, name), "fixture");
            File.WriteAllText(Path.Combine(scripts, "backup-policy.ps1"), "function Read-PortableBackup() {}");
            File.WriteAllText(Path.Combine(scripts, "backup.ps1"), """
                param($Environment)
                if ($Environment -cne "Production") { exit 1 }
                Write-Host "Location: $((Get-Location).Path)-Backups\Production\2026-12-27_10-11-12-123"
                """);
            await kit.BackupAsync();
            Assert.Equal("Manual", Assert.Single(records.History()).Kind);
            var id = "sha256:" + new string('4',64);
            File.WriteAllText(Path.Combine(records.Logs,"release-1.0.26.json"), JsonSerializer.Serialize(new {
                version = "1.0.26", environment = "Production", previous = "1.0.21", commit = new string('b',40),
                migrationsBefore = "A", migrationsAfter = "A", previousImages = new { api = id, client = id }
            }));
            var deploy = Path.Combine(scripts, "deploy.ps1");
            File.WriteAllText(deploy, """
                param($Environment,$Version,[switch]$ManualRollback,[switch]$UseExistingImages,$ManagerRollbackFrom,[switch]$PassThru)
                if (!$ManualRollback -or !$UseExistingImages -or !$PassThru -or $ManagerRollbackFrom -ne '1.0.26' -or
                    $Version -ne '1.0.21' -or $Environment -cne 'Production') { exit 1 }
                Write-Host 'RMS:cancelled'
                """);
            var version = new Version(1,0,26);
            await Assert.ThrowsAsync<InvalidDataException>(() => kit.RollbackAsync(version, "1.0.20"));
            Assert.False(await kit.RollbackAsync(version, "1.0.21"));
            File.WriteAllText(deploy, "exit 0");
            await Assert.ThrowsAsync<InvalidDataException>(() => kit.RollbackAsync(version, "1.0.21"));
        }
        finally { tmp.Delete(true); }
    }
}
