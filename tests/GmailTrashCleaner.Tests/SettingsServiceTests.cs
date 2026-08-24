using GmailTrashCleaner.Models;
using GmailTrashCleaner.Services;
using Xunit;

namespace GmailTrashCleaner.Tests;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "GmailTrashCleaner.Tests", Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_tempDir, "settings.json");

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var service = new SettingsService(SettingsPath);

        var settings = service.Load();

        Assert.Equal(string.Empty, settings.Email);
        Assert.Equal(1000, settings.BatchSize);
    }

    [Fact]
    public void SaveAndLoad_RoundTrips()
    {
        var service = new SettingsService(SettingsPath);

        service.Save(new AppSettings { Email = "user@gmail.com", BatchSize = 2500 });
        var loaded = service.Load();

        Assert.Equal("user@gmail.com", loaded.Email);
        Assert.Equal(2500, loaded.BatchSize);
    }

    [Fact]
    public void Load_CorruptedFile_ReturnsDefaults()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(SettingsPath, "{ this is not json");
        var service = new SettingsService(SettingsPath);

        var settings = service.Load();

        Assert.Equal(string.Empty, settings.Email);
        Assert.Equal(1000, settings.BatchSize);
    }

    [Fact]
    public void SavedFile_NeverContainsPassword()
    {
        var service = new SettingsService(SettingsPath);

        service.Save(new AppSettings { Email = "user@gmail.com", BatchSize = 100 });

        var json = File.ReadAllText(SettingsPath).ToLowerInvariant();
        Assert.DoesNotContain("password", json);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // мусор во временной папке не должен ронять тесты
        }
    }
}
