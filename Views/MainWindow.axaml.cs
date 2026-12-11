using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WideGit.Models;
using WideGit.Services;
using WideGit.ViewModels;

namespace WideGit.Views;

public partial class MainWindow : Window
{
    private readonly TextBox? _logBox;
    private readonly Control? _resizeGrips;
    private ScrollViewer? _logScrollViewer;

    private double _normalWidth = 980;
    private double _normalHeight = 640;
    private PixelPoint? _normalPosition;
    private bool _wasMaximized;
    private bool _restoreMaximized;
    private bool _isOpened;

    public MainWindow()
        : this(SettingsService.Load())
    {
    }

    public MainWindow(WideGitSettings settings)
    {
        InitializeComponent();
        RestoreWindowBounds(settings);

        // DataContext diisi App.axaml.cs (new MainWindow(settings) { DataContext = new MainViewModel(settings) }).

        var headerBar = this.FindControl<Border>("HeaderBar");
        if (headerBar is not null)
        {
            headerBar.PointerPressed += OnHeaderBarPointerPressed;
        }

        var minButton = this.FindControl<Button>("MinButton");
        if (minButton is not null)
        {
            minButton.Click += (_, _) => WindowState = WindowState.Minimized;
        }

        var maxButton = this.FindControl<Button>("MaxButton");
        if (maxButton is not null)
        {
            maxButton.Click += (_, _) => ToggleMaximize();
        }

        var closeButton = this.FindControl<Button>("CloseButton");
        if (closeButton is not null)
        {
            closeButton.Click += (_, _) => Close();
        }

        _resizeGrips = this.FindControl<Control>("ResizeGrips");
        WireResizeGrip("ResizeTop", WindowEdge.North);
        WireResizeGrip("ResizeBottom", WindowEdge.South);
        WireResizeGrip("ResizeLeft", WindowEdge.West);
        WireResizeGrip("ResizeRight", WindowEdge.East);
        WireResizeGrip("ResizeTopLeft", WindowEdge.NorthWest);
        WireResizeGrip("ResizeTopRight", WindowEdge.NorthEast);
        WireResizeGrip("ResizeBottomLeft", WindowEdge.SouthWest);
        WireResizeGrip("ResizeBottomRight", WindowEdge.SouthEast);

        // Log otomatis scroll ke baris terbaru saat tab Logs aktif atau baru dibuka.
        _logBox = this.FindControl<TextBox>("LogBox");
        if (_logBox is not null)
        {
            _logBox.TextChanged += OnLogBoxTextChanged;
        }

        var logsPanel = this.FindControl<Control>("LogsPanel");
        if (logsPanel is not null)
        {
            logsPanel.PropertyChanged += (_, e) =>
            {
                if (e.Property == IsVisibleProperty && logsPanel.IsVisible)
                {
                    Dispatcher.UIThread.Post(ScrollLogsToEnd, DispatcherPriority.Loaded);
                }
            };
        }

        Opened += OnWindowOpened;
        PositionChanged += OnWindowPositionChanged;
        Resized += OnWindowResized;
        Closing += OnWindowClosing;

        PropertyChanged += (_, e) =>
        {
            if (e.Property.Name == nameof(WindowState))
            {
                UpdateMaxIcons();
                if (_isOpened && !_restoreMaximized && WindowState != WindowState.Minimized)
                {
                    _wasMaximized = WindowState == WindowState.Maximized;
                }
            }
        };
    }

    private void WireResizeGrip(string name, WindowEdge edge)
    {
        var grip = this.FindControl<Border>(name);
        if (grip is null)
        {
            return;
        }

        grip.PointerPressed += (_, e) =>
        {
            if (WindowState == WindowState.Normal && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginResizeDrag(edge, e);
            }
        };
    }

    private void RestoreWindowBounds(WideGitSettings settings)
    {
        if (settings.WindowWidth is { } width && width >= MinWidth && !double.IsNaN(width) && !double.IsInfinity(width))
        {
            Width = width;
            _normalWidth = width;
        }

        if (settings.WindowHeight is { } height && height >= MinHeight && !double.IsNaN(height) && !double.IsInfinity(height))
        {
            Height = height;
            _normalHeight = height;
        }

        if (settings.WindowX is { } x && settings.WindowY is { } y)
        {
            var probePoint = new PixelPoint(x + 40, y + 40);
            var screens = Screens?.All;
            var isVisibleOnAnyScreen = screens is not null
                && screens.Any(screen => screen.WorkingArea.Contains(probePoint));
            if (isVisibleOnAnyScreen)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Position = new PixelPoint(x, y);
                _normalPosition = Position;
            }
        }

        _restoreMaximized = settings.WindowMaximized;
        _wasMaximized = settings.WindowMaximized;
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        _isOpened = true;

        if (WindowState == WindowState.Normal && _normalPosition is null)
        {
            _normalPosition = Position;
        }

        if (_restoreMaximized)
        {
            // Terapkan Maximized setelah handle jendela native siap agar tidak tertimpa startup layout Windows.
            Dispatcher.UIThread.Post(() =>
            {
                WindowState = WindowState.Maximized;
                UpdateMaxIcons();
                _restoreMaximized = false;
                _wasMaximized = true;
            }, DispatcherPriority.Loaded);
        }
        else
        {
            UpdateMaxIcons();
        }
    }

    private void OnWindowPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (_isOpened && !_restoreMaximized && WindowState == WindowState.Normal)
        {
            _normalPosition = e.Point;
        }
    }

    private void OnWindowResized(object? sender, WindowResizedEventArgs e)
    {
        if (_isOpened
            && !_restoreMaximized
            && WindowState == WindowState.Normal
            && e.ClientSize.Width >= MinWidth
            && e.ClientSize.Height >= MinHeight)
        {
            _normalWidth = e.ClientSize.Width;
            _normalHeight = e.ClientSize.Height;
        }
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        var isMaximized = _restoreMaximized
            || (WindowState == WindowState.Minimized
                ? _wasMaximized
                : WindowState == WindowState.Maximized);

        if (!_restoreMaximized
            && WindowState == WindowState.Normal
            && ClientSize.Width >= MinWidth
            && ClientSize.Height >= MinHeight)
        {
            _normalWidth = ClientSize.Width;
            _normalHeight = ClientSize.Height;
            _normalPosition = Position;
        }

        if (DataContext is MainViewModel vm)
        {
            vm.CancelOperation();
            vm.SaveWindowState(_normalWidth, _normalHeight, _normalPosition?.X, _normalPosition?.Y, isMaximized);
        }
    }

    private void OnHeaderBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Klik pada tombol window bukan drag: abaikan.
        if (e.Source is Visual source && source.GetSelfAndVisualAncestors().OfType<Button>().Any())
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        BeginMoveDrag(e);
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void UpdateMaxIcons()
    {
        var isMaximized = WindowState == WindowState.Maximized;
        var maxIcon = this.FindControl<Control>("MaxIcon");
        var restoreIcon = this.FindControl<Control>("RestoreIcon");
        if (maxIcon is not null)
        {
            maxIcon.IsVisible = !isMaximized;
        }

        if (restoreIcon is not null)
        {
            restoreIcon.IsVisible = isMaximized;
        }

        if (_resizeGrips is not null)
        {
            _resizeGrips.IsVisible = !isMaximized;
        }
    }

    private void OnLogBoxTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_logBox is null || !_logBox.IsEffectivelyVisible)
        {
            return;
        }

        ScrollLogsToEnd();
    }

    private void ScrollLogsToEnd()
    {
        if (_logBox is null)
        {
            return;
        }

        // Pindah caret ke akhir (ikut meng-scroll tampilan) lalu paksa scroll ke bawah.
        _logBox.CaretIndex = _logBox.Text?.Length ?? 0;
        _logScrollViewer ??= _logBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        _logScrollViewer?.ScrollToEnd();
    }
}
