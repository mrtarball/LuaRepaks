using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;
using LuaToolsGui.Views;
using Microsoft.Extensions.DependencyInjection;

namespace LuaToolsGui;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly IServiceProvider _services;
    private readonly SettingsService _settings;
    private readonly ThemeService _themes;
    private readonly MainViewModel _viewModel;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private bool _reallyExiting;

    private readonly List<string> _navHistory = [];
    private int _historyIndex = -1;
    private WindowState _preBigPictureState = WindowState.Normal;

    // Cached page visual trees kept alive in PageHost via Visibility switching (zero unload/reload stutter).
    private readonly Dictionary<string, FrameworkElement> _pageCache = new(StringComparer.OrdinalIgnoreCase);
    private string? _activePageKey;
    private FrameworkElement? _activePageElement;
    private bool _prewarmStarted;

    public MainWindow(
        MainViewModel viewModel,
        IServiceProvider services,
        SettingsService settings,
        ThemeService themes)
    {
        _services = services;
        _settings = settings;
        _themes = themes;
        _viewModel = viewModel;

        InitializeComponent();
        DataContext = viewModel;

        RestoreWindowBounds();
        _themes.ApplyCurrentTheme(this);

        // Wire Hydra shell navigation & global search callbacks
        viewModel.NavigateRequested = key => NavigateTo(key);
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.IsFocusMode) or nameof(MainViewModel.SidebarWidth))
                MotionHelper.AnimateSidebarWidth(SidebarBorder, viewModel.IsFocusMode ? 0 : viewModel.SidebarWidth);
            else if (e.PropertyName == nameof(MainViewModel.IsAutocompleteOpen) && viewModel.IsAutocompleteOpen)
                AlignAutocompleteDropdown();
        };
        SizeChanged += (_, _) => { if (_viewModel.IsAutocompleteOpen) AlignAutocompleteDropdown(); };
        GlobalSearchBorder.SizeChanged += (_, _) => { if (_viewModel.IsAutocompleteOpen) AlignAutocompleteDropdown(); };
        viewModel.NavigateBackRequested = NavigateBack;
        viewModel.NavigateForwardRequested = NavigateForward;
        viewModel.GlobalSearchRequested = query =>
        {
            NavigateTo("Catalogue");
            var catalogue = _services.GetRequiredService<CatalogueViewModel>();
            _ = catalogue.SearchFromGlobalAsync(query);
        };
        viewModel.OpenLibraryGameRequested = appId =>
        {
            OpenSteamGameDetail(appId);
        };
        viewModel.OpenSavedRepackRequested = repack =>
        {
            OpenSavedGameDetail(repack);
        };
        viewModel.OpenSteamGameDetailRequested = (appId, title) =>
        {
            OpenSteamGameDetail(appId, title);
        };
        viewModel.FetchSteamLuaRequested = (appId, title) =>
        {
            OpenSteamGameDetail(appId, title, openLuaTab: true, autoFetchLua: true);
        };
        viewModel.ToggleBigPictureRequested = ToggleBigPictureMode;

        InitializeTrayIcon();
        Closing += OnWindowClosing;

        Loaded += async (_, _) =>
        {
            _themes.ApplyCurrentTheme(this);
            NavigateTo(_settings.StartupPage);
            SchedulePrimaryTabPrewarm();

            if (_settings.AutoScanLibraryOnStartup)
            {
                var manage = _services.GetRequiredService<ManageViewModel>();
                _ = manage.LoadAsync();
            }

            if (Program.StartBigPicture)
                ToggleBigPictureMode();

            try { await viewModel.InitializeAsync(); }
            catch { /* auth restore failed (e.g. offline) → guest mode */ }
        };
    }

    // ── Hydra Shell Navigation & History (Cached Zero-Teardown Page Host) ──
    private static string CanonicalizePageKey(string pageKey) => pageKey switch
    {
        "Manage" => "Library",
        "Builds" => "GameTools",
        "Catalogue" or "Library" or "Downloads" or "GameTools" or "Fixes" or "Mode" or "Plugin" or "Settings" or "GameDetail" => pageKey,
        _ => "Home",
    };

    private FrameworkElement GetOrMountPage(string canonicalKey)
    {
        if (_pageCache.TryGetValue(canonicalKey, out var cached))
            return cached;

        FrameworkElement page = canonicalKey switch
        {
            "Catalogue" => _services.GetRequiredService<CatalogueView>(),
            "Library" => _services.GetRequiredService<ManageView>(),
            "Downloads" => _services.GetRequiredService<DownloadsView>(),
            "GameTools" => _services.GetRequiredService<BuildsView>(),
            "Fixes" => _services.GetRequiredService<FixesView>(),
            "Mode" => _services.GetRequiredService<ModeView>(),
            "Plugin" => _services.GetRequiredService<PluginView>(),
            "Settings" => _services.GetRequiredService<SettingsView>(),
            "GameDetail" => _services.GetRequiredService<GameDetailView>(),
            _ => _services.GetRequiredService<HomeView>(),
        };

        page.Visibility = Visibility.Collapsed;
        _pageCache[canonicalKey] = page;
        PageHost.Children.Add(page);
        return page;
    }

    private void SchedulePrimaryTabPrewarm()
    {
        if (_prewarmStarted) return;
        _prewarmStarted = true;

        // Pre-construct the primary tabs one-by-one while the UI thread is idle so even the very
        // first click on Library / Catalogue / Downloads / Settings has zero XAML parse hitch.
        // Pages mount Collapsed and defer all data loading until OnActivated().
        _ = PrewarmTabsAsync(["Library", "Catalogue", "Downloads", "Settings"]);
    }

    private async Task PrewarmTabsAsync(string[] keys)
    {
        await Task.Delay(450);
        foreach (string key in keys)
        {
            if (_reallyExiting || !IsLoaded) return;
            await Dispatcher.InvokeAsync(() =>
            {
                if (_reallyExiting || _pageCache.ContainsKey(key)) return;
                GetOrMountPage(key);
            }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(120);
        }
    }

    public void NavigateTo(string pageKey, bool recordHistory = true)
    {
        string canonicalKey = CanonicalizePageKey(pageKey);

        if (canonicalKey == _activePageKey && _activePageElement is not null)
            return;

        FrameworkElement page = GetOrMountPage(canonicalKey);

        if (_activePageElement is not null && !ReferenceEquals(_activePageElement, page))
        {
            MotionHelper.CancelTransition(_activePageElement);
            _activePageElement.Visibility = Visibility.Collapsed;
        }

        page.Visibility = Visibility.Visible;
        _activePageKey = canonicalKey;
        _activePageElement = page;
        _viewModel.ActivePage = canonicalKey;

        MotionHelper.AnimatePageEnter(page);

        if (page is IActivatablePage activatable)
            activatable.OnActivated();

        if (recordHistory)
        {
            if (_historyIndex < 0 || _navHistory[_historyIndex] != canonicalKey)
            {
                if (_historyIndex < _navHistory.Count - 1)
                    _navHistory.RemoveRange(_historyIndex + 1, _navHistory.Count - _historyIndex - 1);
                _navHistory.Add(canonicalKey);
                _historyIndex = _navHistory.Count - 1;
            }
        }

        _viewModel.CanGoBack = _historyIndex > 0;
        _viewModel.CanGoForward = _historyIndex >= 0 && _historyIndex < _navHistory.Count - 1;
    }

    private void NavigateBack()
    {
        if (_historyIndex <= 0) return;
        _historyIndex--;
        NavigateTo(_navHistory[_historyIndex], recordHistory: false);
    }

    private void NavigateForward()
    {
        if (_historyIndex >= _navHistory.Count - 1) return;
        _historyIndex++;
        NavigateTo(_navHistory[_historyIndex], recordHistory: false);
    }

    // Backwards-compatible navigation entrypoints called by App.xaml.cs
    public void NavigateToHome() => NavigateTo("Home");
    public void NavigateToCatalogue() => NavigateTo("Catalogue");
    public void NavigateToAdd()
    {
        var catalogue = _services.GetRequiredService<CatalogueViewModel>();
        catalogue.SourceMode = "Steam";
        NavigateTo("Catalogue");
    }
    public void NavigateToDownloads() => NavigateTo("Downloads");
    public void NavigateToManage() => NavigateTo("Library");
    public void NavigateToBuilds() => NavigateTo("GameTools");
    public void NavigateToSettings() => NavigateTo("Settings");
    public void NavigateToFixes() => NavigateTo("Fixes");
    public void NavigateToPlugin() => NavigateTo("Plugin");
    public void NavigateToMode() => NavigateTo("Mode");

    public void OpenSteamGameDetail(long appId, string? fallbackTitle = null, bool openLuaTab = false, bool autoFetchLua = false)
    {
        var vm = _services.GetRequiredService<GameDetailViewModel>();
        _ = vm.OpenSteamGameAsync(appId, fallbackTitle, openLuaTab, autoFetchLua);
        NavigateTo("GameDetail");
    }

    public void OpenSavedGameDetail(SavedRepackEntry entry)
    {
        var vm = _services.GetRequiredService<GameDetailViewModel>();
        _ = vm.OpenSavedGameAsync(entry);
        NavigateTo("GameDetail");
    }

    public void ToggleBigPictureMode()
    {
        if (BigPictureHost.Visibility == Visibility.Visible)
        {
            if (BigPictureHost.Content is BigPictureView bp) bp.Deactivate();
            BigPictureHost.Visibility = Visibility.Collapsed;
            WindowState = _preBigPictureState;
            return;
        }

        _preBigPictureState = WindowState;
        var view = _services.GetRequiredService<BigPictureView>();
        view.ExitRequested = () =>
        {
            BigPictureHost.Visibility = Visibility.Collapsed;
            WindowState = _preBigPictureState;
            _viewModel.RefreshSidebarLibrary();
        };
        view.OpenSteamGameRequested = (id, title) => OpenSteamGameDetail(id, title);
        view.OpenSavedGameRequested = entry => OpenSavedGameDetail(entry);

        BigPictureHost.Content = view;
        BigPictureHost.Visibility = Visibility.Visible;
        WindowState = WindowState.Maximized;
        view.Activate();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (_viewModel.CommandPalette.IsOpen) _viewModel.CommandPalette.Close();
            else _viewModel.CommandPalette.Open();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _viewModel.IsAutocompleteOpen)
        {
            _viewModel.IsAutocompleteOpen = false;
            e.Handled = true;
        }
    }

    private void AutocompleteScrim_MouseDown(object sender, MouseButtonEventArgs e) =>
        _viewModel.IsAutocompleteOpen = false;

    private void AlignAutocompleteDropdown()
    {
        if (GlobalSearchBorder.ActualWidth <= 0 || AppContent.ActualWidth <= 0) return;

        double searchW = GlobalSearchBorder.ActualWidth;
        double hostW = AppContent.ActualWidth;
        double popupW = Math.Clamp(Math.Max(searchW, 480), 320, Math.Max(320, hostW - 24));

        Point topLeft;
        try { topLeft = GlobalSearchBorder.TranslatePoint(new Point(0, 0), AppContent); }
        catch { return; }

        double left = topLeft.X + (searchW - popupW) * 0.5;
        left = Math.Clamp(left, 12, Math.Max(12, hostW - popupW - 12));

        AutocompletePopupBorder.Width = popupW;
        AutocompletePopupBorder.Margin = new Thickness(Math.Round(left), 4, 0, 0);
    }

    // ── Custom Titlebar Chrome Handlers ──────────────────────────────
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject src && IsInsideInteractiveControl(src))
            return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private static bool IsInsideInteractiveControl(DependencyObject? dep)
    {
        while (dep is not null)
        {
            if (dep is System.Windows.Controls.Primitives.TextBoxBase or System.Windows.Controls.Primitives.ButtonBase)
                return true;
            dep = System.Windows.Media.VisualTreeHelper.GetParent(dep);
        }
        return false;
    }

    private void GlobalSearchBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject src && IsInsideInteractiveControl(src))
            return;
        GlobalSearchBox.Focus();
        e.Handled = true;
    }

    private void ClearGlobalSearch_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.GlobalSearchText = "";
        GlobalSearchBox.Focus();
    }

    private void SidebarFilterBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        SidebarFilterBox.Focus();
    }

    private void GlobalSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            _viewModel.SubmitGlobalSearchCommand.Execute(null);
        else if (e.Key == Key.Escape)
            _viewModel.GlobalSearchText = "";
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // ── Window Bounds Persistence ────────────────────────────────────
    private void RestoreWindowBounds()
    {
        if (!_settings.RememberWindowBounds) return;
        var (w, h, left, top, maximized) = _settings.GetWindowBounds();
        if (w is >= 900 and <= 3840) Width = w.Value;
        if (h is >= 600 and <= 2160) Height = h.Value;
        if (left is not null && top is not null &&
            left.Value >= SystemParameters.VirtualScreenLeft - 100 &&
            top.Value >= SystemParameters.VirtualScreenTop - 100 &&
            left.Value < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            top.Value < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left.Value;
            Top = top.Value;
        }
        if (maximized) WindowState = WindowState.Maximized;
    }

    private void PersistWindowBounds()
    {
        if (!_settings.RememberWindowBounds) return;
        var rect = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (rect.Width >= 600 && rect.Height >= 400)
            _settings.SaveWindowBounds(rect.Width, rect.Height, rect.Left, rect.Top, WindowState == WindowState.Maximized);
    }

    // ── System Tray ──────────────────────────────────────────────────
    private void InitializeTrayIcon()
    {
        _trayIcon = new System.Windows.Forms.NotifyIcon { Text = "LuaRepaks", Visible = false };
        try
        {
            using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/icon.ico"))?.Stream;
            if (stream is not null) _trayIcon.Icon = new System.Drawing.Icon(stream);
        }
        catch { }

        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add(LuaToolsGui.Resources.Strings.Tray_Open, null, (_, _) => RestoreFromTray());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(LuaToolsGui.Resources.Strings.Tray_Exit, null, (_, _) => ExitApp());
        _trayIcon.ContextMenuStrip = menu;
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        PersistWindowBounds();

        if (!_reallyExiting && (_settings.MinimizeToTray || Program.SessionTrayLock))
        {
            e.Cancel = true;
            Hide();
            if (_trayIcon is not null) _trayIcon.Visible = true;
            return;
        }

        if (!_reallyExiting && _settings.ConfirmBeforeExit)
        {
            var choice = MessageBox.Show(
                "Are you sure you want to exit LuaRepaks?",
                "Exit LuaRepaks",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (choice != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        _trayIcon?.Dispose();
        Application.Current.Shutdown();
    }

    private void ExitApp()
    {
        _reallyExiting = true;
        if (_trayIcon is not null) _trayIcon.Visible = false;
        Close();
    }

    public void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        if (_trayIcon is not null) _trayIcon.Visible = false;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    public void StartSilent()
    {
        if (_trayIcon is not null) _trayIcon.Visible = true;
    }

    public void ShowInstallNotification(string message, bool error)
    {
        if (_trayIcon is null || !_settings.EnableTrayBalloons) return;
        _trayIcon.Visible = true;
        _trayIcon.ShowBalloonTip(
            5000,
            "LuaRepaks",
            message,
            error ? System.Windows.Forms.ToolTipIcon.Error : System.Windows.Forms.ToolTipIcon.Info);
    }
}
