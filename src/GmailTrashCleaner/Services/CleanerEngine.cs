using System.Net.Sockets;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;

namespace GmailTrashCleaner.Services;

public sealed record CleanerOptions(string Email, string Password, int BatchSize);

public sealed record CounterSnapshot(DateTime Time, long? TrashCount, long? AllMailCount);

/// <summary>
/// Фоновый цикл очистки корзины Gmail по IMAP: одно соединение на всё (worker + счётчики),
/// порционное удаление по sequence-номерам, автоматическое переподключение без ограничения
/// числа попыток. Пишет только в [Gmail]/Trash; All Mail лишь читается через STATUS.
/// </summary>
public sealed class CleanerEngine
{
    private const string ImapHost = "imap.gmail.com";
    private const int ImapPort = 993;
    private const int SocketTimeoutMs = 300_000;

    private static readonly TimeSpan EmptyTrashPollInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan TooManyConnectionsDelay = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan AllMailStatusInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ProgressLogInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan BatchErrorPause = TimeSpan.FromSeconds(2);

    private readonly CleanerOptions _options;

    private DateTime _lastAllMailStatusUtc = DateTime.MinValue;
    private DateTime _lastProgressLogUtc = DateTime.MinValue;
    private long? _lastAllMailCount;
    private bool _allMailMissingLogged;

    public event Action<string>? LogMessage;
    public event Action<CounterSnapshot>? CountersUpdated;
    public event Action<int>? BatchDeleted;

    public CleanerEngine(CleanerOptions options) => _options = options;

    public async Task RunAsync(CancellationToken ct)
    {
        var everAuthenticated = false;

        while (!ct.IsCancellationRequested)
        {
            using var client = new ImapClient();
            client.Timeout = SocketTimeoutMs;

            try
            {
                Log($"Подключение к {ImapHost}:{ImapPort}…");
                await client.ConnectAsync(ImapHost, ImapPort, SecureSocketOptions.SslOnConnect, ct);
                await client.AuthenticateAsync(_options.Email, _options.Password, ct);
                everAuthenticated = true;
                Log("Соединение установлено, авторизация успешна.");

                var trash = client.GetFolder(SpecialFolder.Trash)
                    ?? throw new FatalCleanerException(
                        "Папка [Gmail]/Trash не найдена. Включите «Показывать в IMAP» для корзины в настройках Gmail → «Ярлыки».");

                var allMail = client.GetFolder(SpecialFolder.All);
                if (allMail is null && !_allMailMissingLogged)
                {
                    _allMailMissingLogged = true;
                    Log("Папка [Gmail]/All Mail не видна по IMAP — её счётчик отображаться не будет.");
                }

                await CleanLoopAsync(trash, allMail, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (FatalCleanerException ex)
            {
                Log(ex.Message);
                Log("Очистка остановлена.");
                return;
            }
            catch (AuthenticationException ex)
            {
                if (IsTooManyConnections(ex.Message))
                {
                    Log($"Gmail: слишком много одновременных подключений. Повтор через {TooManyConnectionsDelay.TotalSeconds:0} с…");
                    if (!await DelayAsync(TooManyConnectionsDelay, ct))
                    {
                        break;
                    }

                    continue;
                }

                if (!everAuthenticated)
                {
                    Log($"Ошибка авторизации: {ex.Message}");
                    Log("Проверьте email и пароль приложения (App Password). Очистка остановлена.");
                    return;
                }

                Log($"Повторная авторизация не удалась: {ex.Message} Новая попытка через {ReconnectDelay.TotalSeconds:0} с…");
                if (!await DelayAsync(ReconnectDelay, ct))
                {
                    break;
                }
            }
            catch (Exception ex) when (IsTransient(ex))
            {
                Log($"Сбой соединения: {Describe(ex)} Переподключение через {ReconnectDelay.TotalSeconds:0} с…");
                if (!await DelayAsync(ReconnectDelay, ct))
                {
                    break;
                }
            }
            finally
            {
                await TryDisconnectAsync(client);
            }
        }

        Log("Очистка остановлена.");
    }

    private async Task CleanLoopAsync(IMailFolder trash, IMailFolder? allMail, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();

            // SELECT обновляет EXISTS — актуальное количество писем в корзине.
            await trash.OpenAsync(FolderAccess.ReadWrite);
            await PublishCountersAsync(trash.Count, allMail, forceAllMailStatus: false);

            if (trash.Count == 0)
            {
                Log($"Корзина пуста. Следующая проверка через {EmptyTrashPollInterval.TotalSeconds:0} с…");
                await Task.Delay(EmptyTrashPollInterval, ct);
                continue;
            }

            var batch = Math.Min(trash.Count, _options.BatchSize);

            try
            {
                // Первые batch писем по sequence-номерам (индексы 0-based → 1:batch).
                var indexes = Enumerable.Range(0, batch).ToList();
                await trash.AddFlagsAsync(indexes, MessageFlags.Deleted, silent: true);
                await trash.ExpungeAsync();
            }
            catch (ImapCommandException ex)
            {
                // «NO System Error (Failure)» на STORE/EXPUNGE — штатное поведение Gmail
                // под нагрузкой: логируем и продолжаем цикл, не останавливая чистку.
                Log($"Gmail вернул ошибку на удаление порции: {ex.Message} Продолжаем.");
                await Task.Delay(BatchErrorPause, ct);
                continue;
            }

            BatchDeleted?.Invoke(batch);
            await PublishCountersAsync(trash.Count, allMail, forceAllMailStatus: true);

            if (DateTime.UtcNow - _lastProgressLogUtc >= ProgressLogInterval)
            {
                _lastProgressLogUtc = DateTime.UtcNow;
                Log($"Удалена порция из {batch:N0} писем; в корзине осталось ~{trash.Count:N0}.");
            }
        }
    }

    private async Task PublishCountersAsync(long trashCount, IMailFolder? allMail, bool forceAllMailStatus)
    {
        if (allMail is not null &&
            (forceAllMailStatus || DateTime.UtcNow - _lastAllMailStatusUtc >= AllMailStatusInterval))
        {
            try
            {
                await allMail.StatusAsync(StatusItems.Count);
                _lastAllMailCount = allMail.Count;
            }
            catch (ImapCommandException ex)
            {
                Log($"Не удалось прочитать счётчик All Mail: {ex.Message}");
            }

            _lastAllMailStatusUtc = DateTime.UtcNow;
        }

        CountersUpdated?.Invoke(new CounterSnapshot(DateTime.Now, trashCount, _lastAllMailCount));
    }

    private void Log(string message) => LogMessage?.Invoke(message);

    private static bool IsTooManyConnections(string? message) =>
        message?.Contains("Too many simultaneous connections", StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsTransient(Exception ex) => ex is
        ImapProtocolException or
        ImapCommandException or
        IOException or
        SocketException or
        SslHandshakeException or
        TimeoutException or
        ServiceNotConnectedException or
        ServiceNotAuthenticatedException;

    private static string Describe(Exception ex) =>
        ex.Message.EndsWith('.') ? ex.Message : ex.Message + ".";

    private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, ct);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task TryDisconnectAsync(ImapClient client)
    {
        try
        {
            if (client.IsConnected)
            {
                // Мягкое завершение: LOGOUT, соединение не бросаем на полуслове.
                await client.DisconnectAsync(true);
            }
        }
        catch
        {
            // соединение могло уже оборваться — при переподключении создаётся новое
        }
    }

    private sealed class FatalCleanerException(string message) : Exception(message);
}
