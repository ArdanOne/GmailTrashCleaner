using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GmailTrashCleaner.Models;
using GmailTrashCleaner.Services;

namespace GmailTrashCleaner.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private const int MaxLogLines = 500;
    private const int MinBatchSize = 1;
    private const int MaxBatchSize = 10_000;

    private readonly SettingsService _settings = new();
    private readonly SpeedEtaCalculator _speed = new(TimeSpan.FromMinutes(10));

    private CancellationTokenSource? _cts;
    private Task? _sessionTask;
    private long _deletedThisSession;
    private long? _lastTrashCount;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial string Email { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial string Password { get; set; }

    [ObservableProperty]
    public partial decimal? BatchSize { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    public partial bool IsRunning { get; set; }

    public bool IsIdle => !IsRunning;

    [ObservableProperty]
    public partial string TrashCountText { get; set; }

    [ObservableProperty]
    public partial string AllMailCountText { get; set; }

    [ObservableProperty]
    public partial string DeletedText { get; set; }

    [ObservableProperty]
    public partial string SpeedText { get; set; }

    [ObservableProperty]
    public partial string EtaText { get; set; }

    public ObservableCollection<string> LogLines { get; } = [];

    public event Action<CounterSnapshot>? ChartPointAdded;

    public MainWindowViewModel()
    {
        var saved = _settings.Load();
        Email = saved.Email;
        Password = string.Empty;
        BatchSize = Math.Clamp(saved.BatchSize, MinBatchSize, MaxBatchSize);
        TrashCountText = "—";
        AllMailCountText = "—";
        DeletedText = "0";
        SpeedText = "—";
        EtaText = "—";

        AppendLog("Готово к запуску. Укажите email, пароль приложения и нажмите Start.");
    }

    private bool CanStart() =>
        !IsRunning && !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrEmpty(Password);

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start()
    {
        var batchSize = (int)Math.Clamp(BatchSize ?? 1000, MinBatchSize, MaxBatchSize);
        BatchSize = batchSize;

        _settings.Save(new AppSettings { Email = Email.Trim(), BatchSize = batchSize });

        _deletedThisSession = 0;
        DeletedText = "0";
        _speed.Reset();
        SpeedText = "—";
        EtaText = "—";

        var engine = new CleanerEngine(new CleanerOptions(Email.Trim(), Password, batchSize));
        engine.LogMessage += message => Dispatcher.UIThread.Post(() => AppendLog(message));
        engine.CountersUpdated += snapshot => Dispatcher.UIThread.Post(() => OnCountersUpdated(snapshot));
        engine.BatchDeleted += count => Dispatcher.UIThread.Post(() => OnBatchDeleted(count));

        _cts = new CancellationTokenSource();
        IsRunning = true;
        AppendLog($"Старт. Размер порции: {batchSize:N0}.");
        _sessionTask = RunSessionAsync(engine, _cts.Token);
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Stop()
    {
        AppendLog("Остановка: ждём завершения текущей IMAP-операции…");
        _cts?.Cancel();
    }

    /// <summary>Мягкая остановка при закрытии окна: отменяет цикл и ждёт его завершения.</summary>
    public async Task ShutdownAsync()
    {
        if (_sessionTask is null)
        {
            return;
        }

        if (IsRunning)
        {
            AppendLog("Закрытие окна: ждём завершения текущей IMAP-операции…");
        }

        _cts?.Cancel();

        try
        {
            await _sessionTask;
        }
        catch
        {
            // на выходе любые ошибки фоновой задачи уже не важны
        }
    }

    private async Task RunSessionAsync(CleanerEngine engine, CancellationToken ct)
    {
        try
        {
            await Task.Run(() => engine.RunAsync(ct), CancellationToken.None);
        }
        catch (Exception ex)
        {
            AppendLog($"Непредвиденная ошибка: {ex.Message}");
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            IsRunning = false;
        }
    }

    private void OnCountersUpdated(CounterSnapshot snapshot)
    {
        _lastTrashCount = snapshot.TrashCount;
        TrashCountText = snapshot.TrashCount?.ToString("N0") ?? "—";
        AllMailCountText = snapshot.AllMailCount?.ToString("N0") ?? "—";

        _speed.AddSample(DateTimeOffset.Now, _deletedThisSession);
        UpdateSpeedAndEta();

        ChartPointAdded?.Invoke(snapshot);
    }

    private void OnBatchDeleted(int count)
    {
        _deletedThisSession += count;
        DeletedText = _deletedThisSession.ToString("N0");

        _speed.AddSample(DateTimeOffset.Now, _deletedThisSession);
        UpdateSpeedAndEta();
    }

    private void UpdateSpeedAndEta()
    {
        var speed = _speed.GetSpeedPerMinute();
        SpeedText = speed is > 0 ? $"{speed.Value:N0} писем/мин" : "—";

        var eta = _lastTrashCount is { } remaining ? _speed.GetEta(remaining) : null;
        EtaText = eta is { } value ? FormatEta(value) : "—";
    }

    private static string FormatEta(TimeSpan eta) => eta switch
    {
        _ when eta <= TimeSpan.Zero => "0 мин",
        { TotalMinutes: < 1 } => "< 1 мин",
        { TotalDays: >= 1 } => $"{(int)eta.TotalDays} д {eta.Hours} ч {eta.Minutes} мин",
        { TotalHours: >= 1 } => $"{(int)eta.TotalHours} ч {eta.Minutes} мин",
        _ => $"{(int)eta.TotalMinutes} мин",
    };

    private void AppendLog(string message)
    {
        LogLines.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
        while (LogLines.Count > MaxLogLines)
        {
            LogLines.RemoveAt(0);
        }
    }
}
