using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using GmailTrashCleaner.Services;
using GmailTrashCleaner.ViewModels;
using ScottPlot;
using ScottPlot.Plottables;

namespace GmailTrashCleaner.Views;

public partial class MainWindow : Window
{
    // ~3,5 суток при точке каждые 15 секунд — дальше старые точки отбрасываются.
    private const int MaxChartPoints = 20_000;

    private static readonly Color AllMailColor = Color.FromHex("#4285F4");
    private static readonly Color TrashColor = Color.FromHex("#EA4335");

    private readonly List<double> _allMailXs = [];
    private readonly List<double> _allMailYs = [];
    private readonly List<double> _trashXs = [];
    private readonly List<double> _trashYs = [];

    private Scatter? _allMailSeries;
    private Scatter? _trashSeries;
    private MainWindowViewModel? _viewModel;
    private bool _closeAfterStop;

    public MainWindow()
    {
        InitializeComponent();
        InitializeChart();

        DataContextChanged += (_, _) => HookViewModel();
        ActualThemeVariantChanged += (_, _) => ApplyChartTheme();
    }

    private void HookViewModel()
    {
        if (_viewModel is not null)
        {
            _viewModel.ChartPointAdded -= OnChartPointAdded;
            _viewModel.LogLines.CollectionChanged -= OnLogLinesChanged;
        }

        _viewModel = DataContext as MainWindowViewModel;
        if (_viewModel is not null)
        {
            _viewModel.ChartPointAdded += OnChartPointAdded;
            _viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
        }
    }

    private void InitializeChart()
    {
        var plot = Chart.Plot;
        plot.Axes.DateTimeTicksBottom();
        plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic
        {
            LabelFormatter = value => value.ToString("N0"),
        };
        plot.Legend.IsVisible = true;
        plot.Legend.Alignment = Alignment.UpperRight;

        // до первой точки график показывает ближайшие полчаса, а не нулевую OADate-эпоху 1899 года
        var now = DateTime.Now;
        plot.Axes.SetLimitsX(now.ToOADate(), now.AddMinutes(30).ToOADate());
        plot.Axes.SetLimitsY(0, 100);

        RebuildSeries();
        ApplyChartTheme();
    }

    private void OnChartPointAdded(CounterSnapshot snapshot)
    {
        var x = snapshot.Time.ToOADate();

        if (snapshot.AllMailCount is { } allMail)
        {
            _allMailXs.Add(x);
            _allMailYs.Add(allMail);
            TrimSeries(_allMailXs, _allMailYs);
        }

        if (snapshot.TrashCount is { } trash)
        {
            _trashXs.Add(x);
            _trashYs.Add(trash);
            TrimSeries(_trashXs, _trashYs);
        }

        RebuildSeries();
        Chart.Refresh();
    }

    private static void TrimSeries(List<double> xs, List<double> ys)
    {
        while (xs.Count > MaxChartPoints)
        {
            xs.RemoveAt(0);
            ys.RemoveAt(0);
        }
    }

    private void RebuildSeries()
    {
        var plot = Chart.Plot;
        lock (plot.Sync)
        {
            if (_allMailSeries is not null)
            {
                plot.Remove(_allMailSeries);
            }

            if (_trashSeries is not null)
            {
                plot.Remove(_trashSeries);
            }

            _allMailSeries = plot.Add.Scatter(_allMailXs.ToArray(), _allMailYs.ToArray());
            _allMailSeries.LegendText = "All Mail";
            _allMailSeries.Color = AllMailColor;
            _allMailSeries.LineWidth = 2;
            _allMailSeries.MarkerStyle.Size = 0;

            _trashSeries = plot.Add.Scatter(_trashXs.ToArray(), _trashYs.ToArray());
            _trashSeries.LegendText = "Корзина (Trash)";
            _trashSeries.Color = TrashColor;
            _trashSeries.LineWidth = 2;
            _trashSeries.MarkerStyle.Size = 0;

            if (_allMailXs.Count > 0 || _trashXs.Count > 0)
            {
                plot.Axes.AutoScale();
            }
        }
    }

    private void ApplyChartTheme()
    {
        var plot = Chart.Plot;
        var dark = ActualThemeVariant == ThemeVariant.Dark;

        lock (plot.Sync)
        {
            if (dark)
            {
                plot.FigureBackground.Color = Color.FromHex("#1e1e1e");
                plot.DataBackground.Color = Color.FromHex("#252526");
                plot.Axes.Color(Color.FromHex("#d4d4d4"));
                plot.Grid.MajorLineColor = Color.FromHex("#3c3c3c");
                plot.Legend.BackgroundColor = Color.FromHex("#2d2d30");
                plot.Legend.OutlineColor = Color.FromHex("#3c3c3c");
                plot.Legend.FontColor = Color.FromHex("#d4d4d4");
            }
            else
            {
                plot.FigureBackground.Color = Colors.White;
                plot.DataBackground.Color = Colors.White;
                plot.Axes.Color(Color.FromHex("#333333"));
                plot.Grid.MajorLineColor = Color.FromHex("#e0e0e0");
                plot.Legend.BackgroundColor = Colors.White;
                plot.Legend.OutlineColor = Color.FromHex("#c0c0c0");
                plot.Legend.FontColor = Color.FromHex("#333333");
            }
        }

        Chart.Refresh();
    }

    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (LogList.ItemCount > 0)
            {
                LogList.ScrollIntoView(LogList.ItemCount - 1);
            }
        }, DispatcherPriority.Background);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Закрытие окна = Stop: мягко останавливаем цикл и лишь потом закрываемся.
        if (_viewModel is { IsRunning: true } && !_closeAfterStop)
        {
            e.Cancel = true;
            _closeAfterStop = true;
            _ = StopThenCloseAsync(_viewModel);
        }

        base.OnClosing(e);
    }

    private async Task StopThenCloseAsync(MainWindowViewModel viewModel)
    {
        await viewModel.ShutdownAsync();
        Close();
    }
}
