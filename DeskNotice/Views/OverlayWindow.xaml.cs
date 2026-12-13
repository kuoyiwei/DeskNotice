using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DeskNotice.Models;
using DeskNotice.Services;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DeskNotice.Views;

public partial class OverlayWindow : Window
{
    private const double EdgeMarginDip = 28;

    private NoticeConfig _currentConfig = new();
    private bool _isHandleInitialized;

    public event Action<double, double, string>? PositionDragged;

    public OverlayWindow()
    {
        InitializeComponent();

        SourceInitialized += OnSourceInitialized;
        SizeChanged += OnOverlaySizeChanged;
        DpiChanged += OnOverlayDpiChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
    }

    public void ApplyConfig(NoticeConfig config)
    {
        _currentConfig = config.Clone();

        Topmost = _currentConfig.IsTopmost;

        HorizontalAlignment hAlign;
        TextAlignment textAlign;
        if (string.Equals(_currentConfig.SubtitleAlignment, "Left", StringComparison.OrdinalIgnoreCase))
        {
            hAlign = HorizontalAlignment.Left;
            textAlign = TextAlignment.Left;
        }
        else if (string.Equals(_currentConfig.SubtitleAlignment, "Center", StringComparison.OrdinalIgnoreCase))
        {
            hAlign = HorizontalAlignment.Center;
            textAlign = TextAlignment.Center;
        }
        else
        {
            hAlign = HorizontalAlignment.Right;
            textAlign = TextAlignment.Right;
        }

        // Main title
        bool hasTitle = !string.IsNullOrWhiteSpace(_currentConfig.Text);
        NoticeTextBlock.Visibility = hasTitle ? Visibility.Visible : Visibility.Collapsed;
        NoticeTextBlock.Text = _currentConfig.Text ?? string.Empty;
        NoticeTextBlock.FontFamily = new FontFamily(
            string.IsNullOrWhiteSpace(_currentConfig.FontFamily) ? "Microsoft YaHei" : _currentConfig.FontFamily);
        NoticeTextBlock.FontSize = Math.Clamp(_currentConfig.FontSize > 0 ? _currentConfig.FontSize : 64, 12, 400);
        NoticeTextBlock.FontWeight = _currentConfig.GetFontWeight();
        NoticeTextBlock.Foreground = _currentConfig.GetForegroundBrush();
        NoticeTextBlock.Opacity = Math.Clamp(_currentConfig.OpacityPercent > 0 ? _currentConfig.OpacityPercent : 100, 10, 100) / 100.0;
        NoticeTextBlock.HorizontalAlignment = hAlign;
        NoticeTextBlock.TextAlignment = textAlign;

        // Subtitle
        bool hasSubtitle = !string.IsNullOrWhiteSpace(_currentConfig.SubtitleText);
        SubtitleTextBlock.Visibility = hasSubtitle ? Visibility.Visible : Visibility.Collapsed;
        SubtitleTextBlock.Margin = hasTitle ? new Thickness(0, 6, 0, 0) : new Thickness(0);
        SubtitleTextBlock.Text = _currentConfig.SubtitleText ?? string.Empty;
        SubtitleTextBlock.FontFamily = new FontFamily(
            string.IsNullOrWhiteSpace(_currentConfig.SubtitleFontFamily) ? "SimHei" : _currentConfig.SubtitleFontFamily);
        SubtitleTextBlock.FontSize = Math.Clamp(_currentConfig.SubtitleFontSize > 0 ? _currentConfig.SubtitleFontSize : 40, 10, 300);
        SubtitleTextBlock.FontWeight = _currentConfig.GetSubtitleFontWeight();
        SubtitleTextBlock.Foreground = _currentConfig.GetSubtitleForegroundBrush();
        SubtitleTextBlock.Opacity = Math.Clamp(_currentConfig.SubtitleOpacityPercent > 0 ? _currentConfig.SubtitleOpacityPercent : 100, 10, 100) / 100.0;
        SubtitleTextBlock.HorizontalAlignment = hAlign;
        SubtitleTextBlock.TextAlignment = textAlign;

        ApplyClickThroughVisuals();
        ApplyWindowStyles();
        Dispatcher.BeginInvoke(UpdatePosition, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void SetTopmost(bool isTopmost)
    {
        _currentConfig.IsTopmost = isTopmost;
        Topmost = isTopmost;
    }

    public void SetClickThrough(bool isClickThrough)
    {
        _currentConfig.IsClickThrough = isClickThrough;
        ApplyClickThroughVisuals();
        ApplyWindowStyles();
    }

    public void SetPositionPreset(string preset, string? targetScreenDeviceName = null)
    {
        _currentConfig.PositionPreset = string.IsNullOrWhiteSpace(preset) ? "TopRight" : preset;
        if (targetScreenDeviceName != null)
        {
            _currentConfig.TargetScreenDeviceName = targetScreenDeviceName;
        }
        _currentConfig.UseCustomPosition = false;
        UpdatePosition();
    }

    public void SetTargetScreen(string targetScreenDeviceName)
    {
        _currentConfig.TargetScreenDeviceName = targetScreenDeviceName ?? string.Empty;
        _currentConfig.UseCustomPosition = false;
        UpdatePosition();
    }

    private void ApplyClickThroughVisuals()
    {
        // When click-through is disabled, use near-zero alpha so users can grab empty gaps between letters to drag.
        RootBorder.Background = _currentConfig.IsClickThrough
            ? Brushes.Transparent
            : new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        RootBorder.Cursor = _currentConfig.IsClickThrough ? Cursors.Arrow : Cursors.SizeAll;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _isHandleInitialized = true;
        ApplyWindowStyles();
        UpdatePosition();
    }

    private void ApplyWindowStyles()
    {
        if (!_isHandleInitialized)
        {
            return;
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.ApplyOverlayWindowStyles(hwnd, _currentConfig.IsClickThrough);
    }

    private void OnOverlaySizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_currentConfig.UseCustomPosition)
        {
            UpdatePosition();
        }
    }

    private void OnOverlayDpiChanged(object sender, DpiChangedEventArgs e)
    {
        if (!_currentConfig.UseCustomPosition)
        {
            Dispatcher.BeginInvoke(UpdatePosition);
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(UpdatePosition);
    }

    public void UpdatePosition()
    {
        if (_currentConfig.UseCustomPosition)
        {
            Left = _currentConfig.CustomLeft;
            Top = _currentConfig.CustomTop;
            return;
        }

        var screen = ScreenHelper.ResolveScreen(_currentConfig.TargetScreenDeviceName);
        if (screen == null)
        {
            var fallbackArea = SystemParameters.WorkArea;
            Left = Math.Max(fallbackArea.Left + 8, fallbackArea.Right - (ActualWidth > 0 ? ActualWidth : DesiredSize.Width) - EdgeMarginDip);
            Top = fallbackArea.Top + EdgeMarginDip;
            return;
        }

        double targetScale = ScreenHelper.GetScreenDpiScale(screen);
        var workArea = screen.WorkingArea; // Physical pixels

        double dipWidth = ActualWidth > 0 ? ActualWidth : DesiredSize.Width;
        double dipHeight = ActualHeight > 0 ? ActualHeight : DesiredSize.Height;
        int physWidth = (int)Math.Round(dipWidth * targetScale);
        int physHeight = (int)Math.Round(dipHeight * targetScale);
        int edgeMarginPx = (int)Math.Round(EdgeMarginDip * targetScale);
        int minSafePx = (int)Math.Round(8 * targetScale);

        int physX;
        int physY;

        switch (_currentConfig.PositionPreset)
        {
            case "TopLeft":
                physX = workArea.Left + edgeMarginPx;
                physY = workArea.Top + edgeMarginPx;
                break;

            case "TopCenter":
                physX = workArea.Left + Math.Max(0, (workArea.Width - physWidth) / 2);
                physY = workArea.Top + edgeMarginPx;
                break;

            case "MiddleLeft":
                physX = workArea.Left + edgeMarginPx;
                physY = workArea.Top + Math.Max(0, (workArea.Height - physHeight) / 2);
                break;

            case "Center":
                physX = workArea.Left + Math.Max(0, (workArea.Width - physWidth) / 2);
                physY = workArea.Top + Math.Max(0, (workArea.Height - physHeight) / 2);
                break;

            case "MiddleRight":
                physX = Math.Max(workArea.Left + minSafePx, workArea.Right - physWidth - edgeMarginPx);
                physY = workArea.Top + Math.Max(0, (workArea.Height - physHeight) / 2);
                break;

            case "BottomLeft":
                physX = workArea.Left + edgeMarginPx;
                physY = Math.Max(workArea.Top + minSafePx, workArea.Bottom - physHeight - edgeMarginPx);
                break;

            case "BottomCenter":
                physX = workArea.Left + Math.Max(0, (workArea.Width - physWidth) / 2);
                physY = Math.Max(workArea.Top + minSafePx, workArea.Bottom - physHeight - edgeMarginPx);
                break;

            case "BottomRight":
                physX = Math.Max(workArea.Left + minSafePx, workArea.Right - physWidth - edgeMarginPx);
                physY = Math.Max(workArea.Top + minSafePx, workArea.Bottom - physHeight - edgeMarginPx);
                break;

            case "TopRight":
            default:
                physX = Math.Max(workArea.Left + minSafePx, workArea.Right - physWidth - edgeMarginPx);
                physY = workArea.Top + edgeMarginPx;
                break;
        }

        if (_isHandleInitialized)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.MoveWindowToPhysicalPosition(hwnd, physX, physY);
        }
        else
        {
            Left = physX / targetScale;
            Top = physY / targetScale;
        }
    }

    private void RootBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_currentConfig.IsClickThrough || e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        try
        {
            DragMove();
            var hwnd = new WindowInteropHelper(this).Handle;
            var screen = Forms.Screen.FromHandle(hwnd);
            _currentConfig.TargetScreenDeviceName = screen.DeviceName;
            _currentConfig.UseCustomPosition = true;
            _currentConfig.CustomLeft = Left;
            _currentConfig.CustomTop = Top;
            PositionDragged?.Invoke(Left, Top, screen.DeviceName);
        }
        catch
        {
            // Ignore drag interruption errors.
        }
    }
}
