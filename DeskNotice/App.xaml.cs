using System;
using System.Threading;
using System.Windows;
using DeskNotice.Models;
using DeskNotice.Services;
using DeskNotice.ViewModels;
using DeskNotice.Views;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace DeskNotice;

public partial class App : Application
{
    private const string SingleInstanceMutexName = "DeskNotice_SingleInstance_Mutex_9F7D2A1C";
    private const string ShowMainWindowEventName = "DeskNotice_ShowMainWindow_Event_9F7D2A1C";

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showMainWindowEvent;
    private Thread? _activationListenerThread;

    private SettingsService _settingsService = null!;
    private AppSettings _settings = null!;
    private TrayIconService _trayIconService = null!;
    private OverlayWindow? _overlayWindow;
    private MainViewModel _mainViewModel = null!;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            try
            {
                using var existingEvent = EventWaitHandle.OpenExisting(ShowMainWindowEventName);
                existingEvent.Set();
            }
            catch
            {
                // Ignore if signaling fails.
            }

            Shutdown();
            return;
        }

        _showMainWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowMainWindowEventName);
        StartActivationListener();

        _settingsService = new SettingsService();
        _settings = _settingsService.Load();

        LocalizationManager.Instance.SetLanguage(_settings.Language);

        if (string.IsNullOrWhiteSpace(_settings.Current.TargetScreenDeviceName))
        {
            _settings.Current.TargetScreenDeviceName = ScreenHelper.GetPrimaryDeviceName();
        }

        ApplyThemeMode(_settings.ThemeMode, save: false);

        CreateOverlayWindow();

        _mainViewModel = new MainViewModel(
            _settings,
            onLiveConfigChanged: OnLiveConfigChanged,
            onCloseRequested: () => _mainWindow?.Hide(),
            onSaveSettingsOnly: () => _settingsService.Save(_settings),
            onOverlayVisibilityChanged: SetOverlayVisibility,
            onTopmostChanged: SetOverlayTopmost,
            onClickThroughChanged: SetOverlayClickThrough,
            onPositionPresetChanged: SetOverlayPositionPreset,
            onTargetScreenChanged: SetOverlayTargetScreen,
            onThemeModeChanged: mode => ApplyThemeMode(mode, save: true),
            onLanguageChanged: ApplyLanguage,
            onExitForUpdateRequested: ExitApplication);

        _mainWindow = new MainWindow(_mainViewModel);

        _trayIconService = new TrayIconService();
        _trayIconService.OpenMainWindowRequested += () => Dispatcher.Invoke(ShowMainWindow);
        _trayIconService.ToggleVisibilityRequested += () => Dispatcher.Invoke(ToggleOverlayVisibility);
        _trayIconService.ToggleTopmostRequested += () => Dispatcher.Invoke(ToggleOverlayTopmost);
        _trayIconService.ExitRequested += () => Dispatcher.Invoke(ExitApplication);

        _trayIconService.UpdateTopmostState(_settings.Current.IsTopmost);

        if (_settings.Current.HasAnyText)
        {
            _overlayWindow!.ApplyConfig(_settings.Current);
            if (_settings.IsOverlayVisible)
            {
                _overlayWindow.Show();
            }
        }

        _trayIconService.UpdateVisibilityState(_settings.IsOverlayVisible);
        _mainViewModel.SyncOverlayVisibility(_settings.IsOverlayVisible);

        // Always show and activate the settings window when launched by double-clicking the executable.
        ShowMainWindow();

        _ = _mainViewModel.CheckForUpdatesSilentlyAsync();
    }

    private void ApplyLanguage(string languageMode)
    {
        var normalized = LocalizationManager.NormalizeLanguageMode(languageMode);
        _settings.Language = normalized;
        LocalizationManager.Instance.SetLanguage(normalized);
        _trayIconService?.UpdateLocalization();
        _mainWindow?.UpdateTitle();
        _settingsService.Save(_settings);
    }

    private void CreateOverlayWindow()
    {
        if (_overlayWindow != null)
        {
            _overlayWindow.PositionDragged -= OnOverlayPositionDragged;
            _overlayWindow.Close();
        }

        _overlayWindow = new OverlayWindow();
        _overlayWindow.PositionDragged += OnOverlayPositionDragged;
    }

    private void ApplyThemeMode(string? themeMode, bool save)
    {
        var normalized = themeMode switch
        {
            "Dark" => "Dark",
            "System" => "System",
            _ => "Light"
        };

        _settings.ThemeMode = normalized;

        ApplicationTheme targetTheme;
        if (normalized == "System")
        {
            var sysTheme = ApplicationThemeManager.GetSystemTheme();
            targetTheme = sysTheme is SystemTheme.Dark or SystemTheme.CapturedMotion or SystemTheme.Glow
                ? ApplicationTheme.Dark
                : ApplicationTheme.Light;
        }
        else
        {
            targetTheme = normalized == "Dark" ? ApplicationTheme.Dark : ApplicationTheme.Light;
        }

        bool hadOverlay = _overlayWindow != null;
        bool wasOverlayVisible = _overlayWindow?.IsVisible == true;

        // Temporarily close overlay before WPF-UI broadcasts theme/DWM updates across Application.Current.Windows.
        if (hadOverlay)
        {
            _overlayWindow!.PositionDragged -= OnOverlayPositionDragged;
            _overlayWindow.Close();
            _overlayWindow = null;
        }

        ApplicationThemeManager.Apply(targetTheme, WindowBackdropType.None, updateAccent: true);

        if (_mainWindow != null)
        {
            WindowBackdrop.ApplyBackdrop(_mainWindow, WindowBackdropType.Mica);
        }

        // Recreate a pristine transparent OverlayWindow after theme switch so DWM/CompositionTarget stays 100% transparent.
        if (hadOverlay)
        {
            CreateOverlayWindow();
            if (_settings.Current.HasAnyText)
            {
                _overlayWindow!.ApplyConfig(_settings.Current);
                if (wasOverlayVisible && _settings.IsOverlayVisible)
                {
                    _overlayWindow.Show();
                }
            }
        }

        if (save)
        {
            _settingsService.Save(_settings);
        }
    }

    private void StartActivationListener()
    {
        _activationListenerThread = new Thread(() =>
        {
            while (_showMainWindowEvent != null)
            {
                try
                {
                    if (_showMainWindowEvent.WaitOne())
                    {
                        Dispatcher.BeginInvoke(ShowMainWindow);
                    }
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    break;
                }
            }
        })
        {
            IsBackground = true
        };
        _activationListenerThread.Start();
    }

    private void OnLiveConfigChanged(NoticeConfig config)
    {
        _settings.Current = config.Clone();
        if (string.IsNullOrWhiteSpace(_settings.Current.TargetScreenDeviceName))
        {
            _settings.Current.TargetScreenDeviceName = ScreenHelper.GetPrimaryDeviceName();
        }

        if (_overlayWindow == null)
        {
            CreateOverlayWindow();
        }

        _overlayWindow!.ApplyConfig(_settings.Current);

        if (_settings.IsOverlayVisible && _settings.Current.HasAnyText)
        {
            if (!_overlayWindow.IsVisible)
            {
                _overlayWindow.Show();
            }

            if (_settings.Current.IsTopmost)
            {
                _overlayWindow.Topmost = false;
                _overlayWindow.Topmost = true;
            }
        }
        else if (_overlayWindow.IsVisible)
        {
            _overlayWindow.Hide();
        }

        _trayIconService.UpdateVisibilityState(_settings.IsOverlayVisible);
        _trayIconService.UpdateTopmostState(_settings.Current.IsTopmost);
    }

    private void OnOverlayPositionDragged(double left, double top, string screenDeviceName)
    {
        _settings.Current.TargetScreenDeviceName = screenDeviceName;
        _settings.Current.UseCustomPosition = true;
        _settings.Current.CustomLeft = left;
        _settings.Current.CustomTop = top;
        _settingsService.Save(_settings);
        _mainViewModel.SyncCustomPosition(left, top, screenDeviceName);
    }

    private void ToggleOverlayVisibility()
    {
        SetOverlayVisibility(!_settings.IsOverlayVisible);
    }

    private void SetOverlayVisibility(bool shouldShow)
    {
        if (_overlayWindow == null)
        {
            CreateOverlayWindow();
        }

        if (!shouldShow)
        {
            _settings.IsOverlayVisible = false;
            _overlayWindow!.Hide();
        }
        else
        {
            _settings.IsOverlayVisible = true;
            if (_settings.Current.HasAnyText)
            {
                if (string.IsNullOrWhiteSpace(_settings.Current.TargetScreenDeviceName))
                {
                    _settings.Current.TargetScreenDeviceName = ScreenHelper.GetPrimaryDeviceName();
                }

                _overlayWindow!.ApplyConfig(_settings.Current);
                if (!_overlayWindow.IsVisible)
                {
                    _overlayWindow.Show();
                }

                if (_settings.Current.IsTopmost)
                {
                    _overlayWindow.Topmost = false;
                    _overlayWindow.Topmost = true;
                }
            }
            else
            {
                _overlayWindow!.Hide();
            }
        }

        _settingsService.Save(_settings);
        _trayIconService.UpdateVisibilityState(_settings.IsOverlayVisible);
        _mainViewModel.SyncOverlayVisibility(_settings.IsOverlayVisible);
    }

    private void ToggleOverlayTopmost()
    {
        SetOverlayTopmost(!_settings.Current.IsTopmost);
    }

    private void SetOverlayTopmost(bool isTopmost)
    {
        _settings.Current.IsTopmost = isTopmost;
        _settingsService.Save(_settings);

        _overlayWindow?.SetTopmost(isTopmost);
        _trayIconService.UpdateTopmostState(isTopmost);
        _mainViewModel.SyncTopmost(isTopmost);
    }

    private void SetOverlayClickThrough(bool isClickThrough)
    {
        _settings.Current.IsClickThrough = isClickThrough;
        _settingsService.Save(_settings);

        _overlayWindow?.SetClickThrough(isClickThrough);
        _mainViewModel.SyncClickThrough(isClickThrough);
    }

    private void SetOverlayPositionPreset(string preset)
    {
        _settings.Current.PositionPreset = string.IsNullOrWhiteSpace(preset) ? "TopRight" : preset;
        if (string.IsNullOrWhiteSpace(_settings.Current.TargetScreenDeviceName))
        {
            _settings.Current.TargetScreenDeviceName = ScreenHelper.GetPrimaryDeviceName();
        }
        _settings.Current.UseCustomPosition = false;
        _settings.Current.CustomLeft = 0;
        _settings.Current.CustomTop = 0;
        _settingsService.Save(_settings);

        _overlayWindow?.SetPositionPreset(_settings.Current.PositionPreset, _settings.Current.TargetScreenDeviceName);
    }

    private void SetOverlayTargetScreen(string screenDeviceName)
    {
        _settings.Current.TargetScreenDeviceName = screenDeviceName;
        _settings.Current.UseCustomPosition = false;
        _settings.Current.CustomLeft = 0;
        _settings.Current.CustomTop = 0;
        _settingsService.Save(_settings);

        _overlayWindow?.SetTargetScreen(screenDeviceName);
    }

    private void ShowMainWindow()
    {
        if (_mainWindow == null)
        {
            return;
        }

        _mainViewModel.LoadFromSettings();

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.Activate();
        _mainWindow.Topmost = true;
        _mainWindow.Topmost = false;
        _mainWindow.Focus();
    }

    private void ExitApplication()
    {
        _mainViewModel?.FlushPendingSave();
        _trayIconService.Dispose();
        if (_mainWindow != null)
        {
            _mainWindow.AllowClose = true;
            _mainWindow.Close();
        }
        _overlayWindow?.Close();

        _showMainWindowEvent?.Dispose();
        _showMainWindowEvent = null;

        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;

        Shutdown();
    }
}
