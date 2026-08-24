namespace GmailTrashCleaner.Models;

public sealed class AppSettings
{
    public string Email { get; set; } = string.Empty;

    public int BatchSize { get; set; } = 1000;
}
