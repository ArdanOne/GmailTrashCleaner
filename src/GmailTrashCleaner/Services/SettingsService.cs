using System.Text.Json;
using GmailTrashCleaner.Models;

namespace GmailTrashCleaner.Services;

/// <summary>
/// Хранит email и размер порции в json в профиле пользователя. Пароль не сохраняется никогда.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private readonly string _filePath;

    public SettingsService()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GmailTrashCleaner",
            "settings.json"))
    {
    }

    public SettingsService(string filePath) => _filePath = filePath;

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_filePath)) ?? new AppSettings();
            }
        }
        catch
        {
            // повреждённый файл настроек не должен мешать запуску приложения
        }

        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, WriteOptions));
        }
        catch
        {
            // сбой записи настроек не критичен для работы очистки
        }
    }
}
