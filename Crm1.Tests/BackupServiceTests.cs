using Crm1.WindowsForms.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Crm1.Tests;

/// <summary>
/// Pruebas de la copia de seguridad diaria de la base de datos (specs/008):
/// copia con nombre del día, sin base no hay copia (ni error), la copia del
/// día se refresca y la rotación conserva solo las últimas 7.
/// </summary>
public sealed class BackupServiceTests : IDisposable
{
    private readonly string _directory;

    public BackupServiceTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(), "opencode", "crm1-tests", $"backup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string DatabasePath => Path.Combine(_directory, "crm1.db");

    private string BackupDirectory => Path.Combine(_directory, "backup");

    private void WriteDatabase(string name = "Ana")
    {
        var legacy = new JsonDataStore(Path.Combine(_directory, "clients.json"), Path.Combine(_directory, "contacts.json"));
        new SqlDataStore(DatabasePath, legacy).SaveClients([Fixtures.Client(name, "12345678Z")]);
    }

    [Fact]
    public void Creates_todays_backup_when_the_database_exists()
    {
        WriteDatabase();

        bool created = BackupService.RunDailyBackup(DatabasePath, BackupDirectory, new DateTime(2026, 11, 16));

        Assert.True(created);
        Assert.True(File.Exists(Path.Combine(BackupDirectory, "crm1-2026-11-16.db")));
        var copy = new SqlDataStore(Path.Combine(BackupDirectory, "crm1-2026-11-16.db"));
        Assert.Equal("Ana", Assert.Single(copy.LoadClients()).FirstName);
    }

    [Fact]
    public void Without_database_nothing_is_copied_and_nothing_fails()
    {
        // Primera ejecución: sin base no hay copia (no es un error).
        bool created = BackupService.RunDailyBackup(DatabasePath, BackupDirectory, new DateTime(2026, 11, 16));

        Assert.False(created);
        Assert.False(Directory.Exists(BackupDirectory));
    }

    [Fact]
    public void Running_twice_the_same_day_refreshes_the_single_copy()
    {
        WriteDatabase();
        DateTime today = new(2026, 11, 16);

        BackupService.RunDailyBackup(DatabasePath, BackupDirectory, today);
        WriteDatabase("Luis");
        BackupService.RunDailyBackup(DatabasePath, BackupDirectory, today);

        string[] backups = Directory.GetFiles(BackupDirectory, "crm1-*.db");
        Assert.Single(backups);
        Assert.Equal("Luis", Assert.Single(new SqlDataStore(backups[0]).LoadClients()).FirstName);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Damaged_database_never_replaces_or_rotates_valid_copies(bool truncated)
    {
        WriteDatabase();
        DateTime today = new(2026, 11, 16);
        for (int i = 0; i < BackupService.KeepCount; i++)
        {
            BackupService.RunDailyBackup(DatabasePath, BackupDirectory, today.AddDays(-i));
        }
        var saved = Directory.GetFiles(BackupDirectory).ToDictionary(path => path, File.ReadAllBytes);
        byte[] damaged = truncated ? [] : "base dañada"u8.ToArray();
        File.WriteAllBytes(DatabasePath, damaged);

        foreach (DateTime date in new[] { today, today.AddDays(1) })
        {
            Assert.Throws<InvalidDataException>(() => BackupService.RunDailyBackup(DatabasePath, BackupDirectory, date));
            Assert.Equal(damaged, File.ReadAllBytes(DatabasePath));
            Assert.Equal(saved.Count, Directory.GetFiles(BackupDirectory).Length);
            foreach ((string path, byte[] bytes) in saved)
            {
                Assert.Equal(bytes, File.ReadAllBytes(path));
            }
        }
    }

    [Theory]
    [InlineData("UPDATE Clients SET RegistrationDate = 'Fecha ilegible'")]
    [InlineData("DELETE FROM SchemaInfo")]
    [InlineData("ALTER TABLE Quotes RENAME COLUMN Id TO InvalidId")]
    public void A_readable_sqlite_file_with_unreadable_crm_data_cannot_replace_the_copy(string damage)
    {
        WriteDatabase();
        DateTime day = new(2026, 11, 16);
        BackupService.RunDailyBackup(DatabasePath, BackupDirectory, day);
        string path = Assert.Single(Directory.GetFiles(BackupDirectory));
        byte[] before = File.ReadAllBytes(path);
        using (var connection = SqlDataStore.CreateConnection(DatabasePath, SqliteOpenMode.ReadWrite))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = damage;
            command.ExecuteNonQuery();
        }
        Assert.Throws<InvalidDataException>(() => BackupService.RunDailyBackup(DatabasePath, BackupDirectory, day));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void SQLite_with_a_valid_header_and_a_truncated_page_is_rejected()
    {
        WriteDatabase();
        DateTime day = new(2026, 11, 16);
        BackupService.RunDailyBackup(DatabasePath, BackupDirectory, day);
        string path = Assert.Single(Directory.GetFiles(BackupDirectory));
        byte[] before = File.ReadAllBytes(path);
        using (var file = File.OpenWrite(DatabasePath))
        {
            file.SetLength(file.Length / 2);
        }
        byte[] damaged = File.ReadAllBytes(DatabasePath);
        Assert.Throws<InvalidDataException>(() => BackupService.RunDailyBackup(DatabasePath, BackupDirectory, day));
        Assert.Throws<InvalidOperationException>(() => new SqlDataStore(DatabasePath));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(damaged, File.ReadAllBytes(DatabasePath));
    }

    [Fact]
    public void Failure_to_replace_the_copy_leaves_it_intact_and_removes_the_temporary_file()
    {
        WriteDatabase();
        DateTime day = new(2026, 11, 16);
        BackupService.RunDailyBackup(DatabasePath, BackupDirectory, day);
        string path = Assert.Single(Directory.GetFiles(BackupDirectory));
        byte[] before = File.ReadAllBytes(path);
        WriteDatabase("Luis");
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<InvalidOperationException>(() => BackupService.RunDailyBackup(DatabasePath, BackupDirectory, day));
        }
        Assert.Single(Directory.GetFiles(BackupDirectory));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal("Luis", Assert.Single(new SqlDataStore(DatabasePath).LoadClients()).FirstName);
    }

    [Fact]
    public void Rotation_keeps_only_the_last_seven_copies()
    {
        WriteDatabase();

        // Seis días de copias previas (del 10 al 15) y la de hoy (16).
        for (int day = 10; day <= 15; day++)
        {
            BackupService.RunDailyBackup(DatabasePath, BackupDirectory, new DateTime(2026, 11, day));
        }
        BackupService.RunDailyBackup(DatabasePath, BackupDirectory, new DateTime(2026, 11, 16));

        // Día 17: al hacer la copia nueva, la del 10 se retira (7 en total).
        BackupService.RunDailyBackup(DatabasePath, BackupDirectory, new DateTime(2026, 11, 17));

        string[] backups = Directory.GetFiles(BackupDirectory, "crm1-*.db").OrderBy(name => name).ToArray();
        Assert.Equal(BackupService.KeepCount, backups.Length);
        Assert.DoesNotContain(backups, name => name.Contains("2026-11-10"));
        Assert.Contains(backups, name => name.Contains("2026-11-11"));
        Assert.Contains(backups, name => name.Contains("2026-11-17"));
    }

    [Fact]
    public void Unrelated_files_in_the_backup_folder_are_untouched()
    {
        WriteDatabase();
        Directory.CreateDirectory(BackupDirectory);
        string unrelated = Path.Combine(BackupDirectory, "notas.txt");
        File.WriteAllText(unrelated, "no es una copia");

        BackupService.RunDailyBackup(DatabasePath, BackupDirectory, new DateTime(2026, 11, 16));

        Assert.True(File.Exists(unrelated));
        Assert.Single(Directory.GetFiles(BackupDirectory, "crm1-*.db"));
    }
}
