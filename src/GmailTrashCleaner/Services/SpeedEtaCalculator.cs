namespace GmailTrashCleaner.Services;

/// <summary>
/// Скользящая скорость удаления (писем в минуту) по накопительному счётчику и оценка ETA.
/// </summary>
public sealed class SpeedEtaCalculator
{
    private readonly TimeSpan _window;
    private readonly List<(DateTimeOffset Time, long Total)> _samples = [];

    public SpeedEtaCalculator(TimeSpan window)
    {
        if (window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(window));
        }

        _window = window;
    }

    public void AddSample(DateTimeOffset time, long totalDeleted)
    {
        _samples.Add((time, totalDeleted));

        // Оставляем один образец за границей окна, чтобы разница покрывала всё окно целиком.
        var cutoff = time - _window;
        while (_samples.Count > 2 && _samples[1].Time <= cutoff)
        {
            _samples.RemoveAt(0);
        }
    }

    public double? GetSpeedPerMinute()
    {
        if (_samples.Count < 2)
        {
            return null;
        }

        var first = _samples[0];
        var last = _samples[^1];
        var minutes = (last.Time - first.Time).TotalMinutes;
        if (minutes <= 0)
        {
            return null;
        }

        return (last.Total - first.Total) / minutes;
    }

    public TimeSpan? GetEta(long remaining)
    {
        if (remaining <= 0)
        {
            return TimeSpan.Zero;
        }

        var speed = GetSpeedPerMinute();
        if (speed is null or <= 0)
        {
            return null;
        }

        return TimeSpan.FromMinutes(remaining / speed.Value);
    }

    public void Reset() => _samples.Clear();
}
