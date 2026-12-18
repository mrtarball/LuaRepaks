using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using LuaToolsGui.Models;
using LuaToolsGui.Services;
using LuaToolsGui.ViewModels;

namespace LuaToolsGui.Views;

public partial class BigPictureItem : ObservableObject
{
    public string Title { get; init; } = "";
    public string Initial => string.IsNullOrWhiteSpace(Title) ? "?" : Title.Trim()[..1].ToUpperInvariant();
    public long? SteamAppId { get; init; }
    public SavedRepackEntry? SavedEntry { get; init; }
    public DateTime AddedAt { get; init; }
    public List<string> Collections { get; init; } = [];
    public double PlaytimeMinutes { get; set; }
    public int? MetacriticScore { get; set; }

    public string GameKey => SteamAppId.HasValue ? $"steam:{SteamAppId.Value}" : (SavedEntry?.Id ?? Title);

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRibbon))]
    [NotifyPropertyChangedFor(nameof(RibbonText))]
    [NotifyPropertyChangedFor(nameof(RibbonColor))]
    private bool _isFavorite;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRibbon))]
    [NotifyPropertyChangedFor(nameof(RibbonText))]
    [NotifyPropertyChangedFor(nameof(RibbonColor))]
    private string _status = "None";

    [ObservableProperty] private string _playtimeLabel = "0 minutes";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _yearLabel = "";
    [ObservableProperty] private string _releaseDateText = "";
    [ObservableProperty] private string _developerLabel = "";
    public List<string> Genres { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnyArt))]
    [NotifyPropertyChangedFor(nameof(EffectiveHero))]
    private ImageSource? _poster;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnyArt))]
    [NotifyPropertyChangedFor(nameof(EffectiveHero))]
    private ImageSource? _hero;

    [ObservableProperty] private ImageSource? _logo;

    public bool HasAnyArt => Poster is not null || Hero is not null;
    public ImageSource? EffectiveHero => Hero ?? Poster;

    public bool IsNewToLibrary => (DateTime.Now - AddedAt).TotalHours <= 48 && PlaytimeMinutes <= 0;

    public bool HasRibbon => IsFavorite || Status.Equals("Playing", StringComparison.OrdinalIgnoreCase) || IsNewToLibrary;

    public string RibbonText => IsFavorite
        ? "★ FAVORITE"
        : Status.Equals("Playing", StringComparison.OrdinalIgnoreCase)
            ? "PLAYING"
            : "NEW TO LIBRARY";

    public string RibbonColor => IsFavorite
        ? "#D97706"
        : Status.Equals("Playing", StringComparison.OrdinalIgnoreCase)
            ? "#059669"
            : "#0284C7";
}

public partial class BigPictureView : UserControl
{
    private readonly GamepadService _gamepad;
    private readonly ConsoleAudioService _audio;
    private readonly ManageViewModel _manage;
    private readonly SettingsService _settings;
    private readonly AuthService _auth;
    private readonly CoverCache _covers;
    private readonly SteamAppInfoCache _appInfo;
    private readonly SteamService _steam;
    private readonly PlaytimeTrackerService _playtime;
    private readonly SaveBackupService _saveBackups;
    private readonly ToastService _toast;

    private readonly ObservableCollection<BigPictureItem> _visibleItems = [];
    private List<BigPictureItem> _allItems = [];
    private CancellationTokenSource? _artCts;
    private readonly DispatcherTimer _clockTimer;
    private readonly Stopwatch _frameWatch = new();

    private int _index;
    private string _activeShelf = "Recent";
    private string _activeLowerTab = "Overview";
    private bool _heroLayerToggle;
    private bool _physicsActive;
    private bool _isDetailModeOpen;
    private DateTime _lastLaunchUtc = DateTime.MinValue;
    private double _currentScrollOffset;
    private double _targetScrollOffset;
    private double _lastFrameSec;

    private static readonly string[] ShelfOrder = ["Recent", "All", "Favorites", "Playing"];
    private static readonly string[] StatusCycleOrder = ["None", "Playing", "Backlog", "Completed", "Dropped"];

    public Action? ExitRequested { get; set; }
    public Action<long, string>? OpenSteamGameRequested { get; set; }
    public Action<SavedRepackEntry>? OpenSavedGameRequested { get; set; }

    public BigPictureView(
        GamepadService gamepad,
        ConsoleAudioService audio,
        ManageViewModel manage,
        SettingsService settings,
        AuthService auth,
        CoverCache covers,
        SteamAppInfoCache appInfo,
        SteamService steam,
        PlaytimeTrackerService playtime,
        SaveBackupService saveBackups,
        ToastService toast)
    {
        InitializeComponent();
        _gamepad = gamepad;
        _audio = audio;
        _manage = manage;
        _settings = settings;
        _auth = auth;
        _covers = covers;
        _appInfo = appInfo;
        _steam = steam;
        _playtime = playtime;
        _saveBackups = saveBackups;
        _toast = toast;

        CarouselItems.ItemsSource = _visibleItems;

        _gamepad.ButtonPressed += OnGamepadAction;
        _gamepad.ConnectionChanged += UpdateControllerBadge;
        _gamepad.ForegroundChanged += isFg => _audio.IsFocusPaused = !isFg;
        _manage.LibraryUpdated += OnLibraryUpdated;
        _auth.AuthStateChanged += () => Dispatcher.InvokeAsync(LoadUserAvatar);
        IntroOverlay.Completed += OnIntroCompleted;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _clockTimer.Tick += (_, _) => UpdateClock();
    }

    public async void Activate(bool playIntro = true)
    {
        _isDetailModeOpen = false;
        _audio.IsFocusPaused = false;
        ConsoleDetailOverlay.Visibility = Visibility.Collapsed;
        UpdateClock();
        _clockTimer.Start();
        UpdateControllerBadge(_gamepad.IsConnected);
        UpdateAudioVisuals();
        LoadUserAvatar();
        _audio.StartSession();
        _gamepad.Start();
        StartPhysicsLoop();

        if (playIntro)
        {
            ConsoleContentRoot.Opacity = 0.0;
            IntroOverlay.Play(_audio);
        }
        else
        {
            IntroOverlay.Visibility = Visibility.Collapsed;
            ConsoleContentRoot.Opacity = 1.0;
        }

        _ = Dispatcher.BeginInvoke(() =>
        {
            Focus();
            Keyboard.Focus(this);
        });

        if (_manage.AllTilesSnapshot.Count == 0)
        {
            FocusedTitle.Text = "Loading your library…";
            try { await _manage.LoadAsync(); } catch { }
        }

        BuildAllItems();
        BuildCollectionChips();
        ApplyShelfFilter(_activeShelf);
        SwitchLowerTab(_activeLowerTab);
        _ = ResolveAllArtworkAsync(_allItems);
    }

    public void Deactivate()
    {
        _artCts?.Cancel();
        _clockTimer.Stop();
        StopPhysicsLoop();
        IntroOverlay.Skip();
        _isDetailModeOpen = false;
        ConsoleDetailOverlay.Visibility = Visibility.Collapsed;
        _gamepad.Stop();
        _audio.StopSession();
    }

    private void OnIntroCompleted()
    {
        if (MotionHelper.ReduceAnimations)
        {
            ConsoleContentRoot.Opacity = 1.0;
            ConsoleContentSlide.Y = 0;
        }
        else
        {
            var ease = new QuarticEase { EasingMode = EasingMode.EaseOut };
            ConsoleContentRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
            ConsoleContentSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(460)) { EasingFunction = ease });
        }

        Dispatcher.BeginInvoke(() =>
        {
            Focus();
            Keyboard.Focus(this);
        });
    }

    private void StartPhysicsLoop()
    {
        if (_physicsActive) return;
        _physicsActive = true;
        _frameWatch.Restart();
        _lastFrameSec = 0;
        CompositionTarget.Rendering += OnPhysicsFrame;
    }

    private void StopPhysicsLoop()
    {
        if (!_physicsActive) return;
        _physicsActive = false;
        CompositionTarget.Rendering -= OnPhysicsFrame;
    }

    private void OnPhysicsFrame(object? sender, EventArgs e)
    {
        double now = _frameWatch.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastFrameSec, 0.001, 0.05);
        _lastFrameSec = now;

        double diff = _targetScrollOffset - _currentScrollOffset;
        if (Math.Abs(diff) > 0.25)
        {
            double alpha = 1.0 - Math.Exp(-13.5 * dt);
            _currentScrollOffset += diff * alpha;
            CarouselScroller.ScrollToHorizontalOffset(_currentScrollOffset);

            double maxOff = Math.Max(1.0, CarouselScroller.ScrollableWidth);
            double norm = Math.Clamp(_currentScrollOffset / maxOff, 0, 1);
            HeroParallaxShift.X = (0.5 - norm) * 28.0;
        }
        else if (Math.Abs(diff) > 0.01)
        {
            _currentScrollOffset = _targetScrollOffset;
            CarouselScroller.ScrollToHorizontalOffset(_currentScrollOffset);
        }
    }

    private void OnLibraryUpdated()
    {
        if (!IsVisible) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (_allItems.Count == 0 && _manage.AllTilesSnapshot.Count > 0)
            {
                BuildAllItems();
                BuildCollectionChips();
                ApplyShelfFilter(_activeShelf);
                _ = ResolveAllArtworkAsync(_allItems);
            }
        });
    }

    private void UpdateClock() => ClockText.Text = DateTime.Now.ToString("h:mm tt");

    private void LoadUserAvatar()
    {
        if (!string.IsNullOrWhiteSpace(_auth.AvatarUrl))
        {
            try
            {
                var bmp = new BitmapImage(new Uri(_auth.AvatarUrl, UriKind.Absolute));
                UserAvatarBrush.ImageSource = bmp;
                UserAvatarCircle.Visibility = Visibility.Visible;
                UserAvatarFallbackIcon.Visibility = Visibility.Collapsed;
                return;
            }
            catch { }
        }
        UserAvatarCircle.Visibility = Visibility.Collapsed;
        UserAvatarFallbackIcon.Visibility = Visibility.Visible;
    }

    private void UpdateControllerBadge(bool connected)
    {
        ControllerDot.Fill = new SolidColorBrush(connected
            ? Color.FromRgb(0x10, 0xB9, 0x81)
            : Color.FromRgb(0x71, 0x71, 0x7A));
        ControllerStatusLabel.Text = connected ? "Controller" : "Keyboard";
    }

    private void UpdateAudioVisuals()
    {
        bool muted = _audio.IsMuted;
        AudioIcon.Symbol = muted ? Wpf.Ui.Controls.SymbolRegular.SpeakerMute24 : Wpf.Ui.Controls.SymbolRegular.Speaker224;
        AudioIcon.Foreground = new SolidColorBrush(muted ? Color.FromRgb(0x71, 0x71, 0x7A) : Color.FromRgb(0x34, 0xD3, 0x99));
        AudioStatusText.Text = muted ? "Muted" : "Audio On";
        AmbientToggleBtn.Content = _audio.IsAmbientEnabled ? "Ambient Pad: ON" : "Ambient Pad: OFF";
    }

    private void BuildAllItems()
    {
        var list = new List<BigPictureItem>();

        foreach (var saved in _settings.GetSavedRepacks())
        {
            list.Add(new BigPictureItem
            {
                Title = saved.Title,
                SavedEntry = saved,
                AddedAt = saved.LastPlayedAt ?? saved.SavedAt,
                IsFavorite = saved.IsFavorite,
                Status = string.IsNullOrWhiteSpace(saved.Status) ? "None" : saved.Status,
                PlaytimeMinutes = saved.PlaytimeMinutes,
                PlaytimeLabel = saved.PlaytimeLabel,
                Collections = saved.Collections.ToList(),
                Genres = saved.Genres.ToList(),
                DeveloperLabel = saved.SourceName,
                Description = saved.HasLocalExe
                    ? $"Local game ready to launch ({Path.GetFileName(saved.LocalExecutablePath)})."
                    : "Link a local executable to launch directly and track playtime automatically.",
            });
        }

        foreach (var tile in _manage.AllTilesSnapshot)
        {
            var meta = _settings.GetGameMeta($"steam:{tile.AppId}");
            var overview = _appInfo.GetOverview(tile.AppId);
            var filter = _appInfo.GetFilterData(tile.AppId);

            list.Add(new BigPictureItem
            {
                Title = tile.Name,
                SteamAppId = tile.AppId,
                AddedAt = tile.AddedAt,
                IsFavorite = meta.IsFavorite,
                Status = string.IsNullOrWhiteSpace(meta.Status) ? "None" : meta.Status,
                PlaytimeMinutes = meta.PlaytimeMinutes,
                PlaytimeLabel = meta.PlaytimeLabel,
                Collections = meta.Collections.ToList(),
                Poster = tile.EffectivePoster,
                Hero = tile.Cover,
                Description = overview?.ShortDescription ?? "",
                YearLabel = filter?.ReleaseYear is { } y ? y.ToString() : "",
                ReleaseDateText = filter?.ReleaseDateText ?? "",
                MetacriticScore = filter?.Metacritic,
                DeveloperLabel = overview?.DeveloperLabel ?? "",
                Genres = overview?.Genres.ToList() ?? [],
            });
        }

        _allItems = list;
    }

    private void BuildCollectionChips()
    {
        CollectionChipsPanel.Children.Clear();
        var names = new List<string> { "All Games", "★ Favorites", "Playing", "Backlog", "Completed" };
        foreach (string c in _settings.GetCustomCollections())
            if (!names.Contains(c, StringComparer.OrdinalIgnoreCase)) names.Add(c);

        foreach (string name in names)
        {
            var btn = new Button
            {
                Content = name,
                Margin = new Thickness(0, 0, 8, 8),
                Style = (Style)FindResource("DeckGlassButton"),
                Tag = name,
            };
            btn.Click += (_, _) =>
            {
                _audio.Play(ConsoleSfx.ShelfRight, gain: 0.78f);
                string key = name switch
                {
                    "All Games" => "All",
                    "★ Favorites" => "Favorites",
                    "Playing" => "Playing",
                    "Backlog" => "Status:Backlog",
                    "Completed" => "Status:Completed",
                    _ => "Collection:" + name,
                };
                ApplyShelfFilter(key);
            };
            CollectionChipsPanel.Children.Add(btn);
        }
    }

    private void ApplyShelfFilter(string shelf)
    {
        _activeShelf = shelf;
        HighlightShelfTab(shelf);

        ShelfTitleHeading.Text = shelf switch
        {
            "Recent" => "Recent Games",
            "All" => "All Games",
            "Favorites" => "★ Favorites",
            "Playing" => "Currently Playing",
            _ when shelf.StartsWith("Status:") => shelf["Status:".Length..],
            _ when shelf.StartsWith("Collection:") => shelf["Collection:".Length..],
            _ => "Library",
        };

        IEnumerable<BigPictureItem> query = shelf switch
        {
            "Recent" => _allItems.OrderByDescending(i => i.AddedAt),
            "Favorites" => _allItems.Where(i => i.IsFavorite).OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            "Playing" => _allItems.Where(i => i.Status.Equals("Playing", StringComparison.OrdinalIgnoreCase)),
            _ when shelf.StartsWith("Status:") =>
                _allItems.Where(i => i.Status.Equals(shelf["Status:".Length..], StringComparison.OrdinalIgnoreCase)),
            _ when shelf.StartsWith("Collection:") =>
                _allItems.Where(i => i.Collections.Contains(shelf["Collection:".Length..], StringComparer.OrdinalIgnoreCase)),
            _ => _allItems.OrderByDescending(i => i.IsFavorite).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
        };

        _visibleItems.Clear();
        foreach (var item in query)
        {
            item.IsSelected = false;
            _visibleItems.Add(item);
        }

        _index = 0;
        _currentScrollOffset = 0;
        _targetScrollOffset = 0;
        CarouselScroller.ScrollToHorizontalOffset(0);
        ApplySelection();
    }

    private void HighlightShelfTab(string shelf)
    {
        Button[] tabs = [ShelfRecentBtn, ShelfAllBtn, ShelfFavBtn, ShelfPlayingBtn];
        foreach (var btn in tabs)
        {
            bool active = string.Equals(btn.Tag as string, shelf, StringComparison.OrdinalIgnoreCase);
            btn.Background = new SolidColorBrush(active ? Color.FromArgb(0xEE, 0xF4, 0xF4, 0xF5) : Colors.Transparent);
            btn.Foreground = new SolidColorBrush(active ? Color.FromRgb(0x09, 0x0B, 0x0F) : Color.FromRgb(0xB4, 0xB4, 0xBC));
        }
    }

    private void SwitchLowerTab(string tab)
    {
        _activeLowerTab = tab;
        LowerOverviewPanel.Visibility = tab == "Overview" ? Visibility.Visible : Visibility.Collapsed;
        LowerCollectionsPanel.Visibility = tab == "Collections" ? Visibility.Visible : Visibility.Collapsed;
        LowerAudioPanel.Visibility = tab == "Audio" ? Visibility.Visible : Visibility.Collapsed;

        Button[] tabs = [DeckOverviewTab, DeckCollectionsTab, DeckAudioTab];
        foreach (var btn in tabs)
        {
            bool active = string.Equals(btn.Tag as string, tab, StringComparison.OrdinalIgnoreCase);
            btn.Background = new SolidColorBrush(active ? Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF) : Colors.Transparent);
            btn.Foreground = new SolidColorBrush(active ? Colors.White : Color.FromRgb(0xA1, 0xA1, 0xAA));
        }
    }

    private async Task ResolveAllArtworkAsync(List<BigPictureItem> items)
    {
        _artCts?.Cancel();
        var cts = _artCts = new CancellationTokenSource();
        var ct = cts.Token;
        string? steamPath = _steam.EffectivePath;

        try
        {
            await Parallel.ForEachAsync(
                items,
                new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = ct },
                async (item, token) =>
                {
                    if (item.SavedEntry is { } saved)
                    {
                        string? custom = CoverCache.GetCustomCoverPath(saved.Id) ?? saved.CustomCoverPath;
                        string? src = !string.IsNullOrWhiteSpace(custom) && File.Exists(custom) ? custom : saved.CoverUrl;
                        if (!string.IsNullOrWhiteSpace(src))
                        {
                            ImageSource? bmp = File.Exists(src) ? LoadFrozen(src, 460) : LoadRemoteFrozen(src);
                            if (bmp is not null && !token.IsCancellationRequested)
                            {
                                await Dispatcher.InvokeAsync(() =>
                                {
                                    item.Poster = bmp;
                                    item.Hero = bmp;
                                    if (IsFocusedItem(item)) RefreshFocusedVisuals(item, crossfade: false);
                                });
                            }
                        }
                        return;
                    }

                    if (item.SteamAppId is not { } appId) return;

                    string? posterPath = await _covers.EnsurePosterAsync(appId, steamPath, token)
                                      ?? CoverCache.TryFindSteamLibraryCacheArt(steamPath, appId, preferSquareIcon: false)
                                      ?? await LuaTileViewModel.ResolveCoverFileAsync(appId, _appInfo, _covers);

                    if (posterPath is not null && !token.IsCancellationRequested)
                    {
                        var posterBmp = LoadFrozen(posterPath, 420);
                        if (posterBmp is not null)
                        {
                            await Dispatcher.InvokeAsync(() =>
                            {
                                item.Poster = posterBmp;
                                item.Hero ??= posterBmp;
                                if (IsFocusedItem(item)) RefreshFocusedVisuals(item, crossfade: false);
                            });
                        }
                    }

                    string? heroPath = await _covers.EnsureHeroAsync(appId, steamPath, token)
                                    ?? _covers.GetLocalPath(appId)
                                    ?? posterPath;

                    if (heroPath is not null && !token.IsCancellationRequested)
                    {
                        var heroBmp = LoadFrozen(heroPath, 1440);
                        if (heroBmp is not null)
                        {
                            await Dispatcher.InvokeAsync(() =>
                            {
                                item.Hero = heroBmp;
                                if (IsFocusedItem(item)) RefreshFocusedVisuals(item, crossfade: false);
                            });
                        }
                    }

                    string? logoPath = await _covers.EnsureLogoAsync(appId, steamPath, token);
                    if (logoPath is not null && !token.IsCancellationRequested)
                    {
                        var logoBmp = LoadFrozen(logoPath, 600);
                        if (logoBmp is not null)
                        {
                            await Dispatcher.InvokeAsync(() =>
                            {
                                item.Logo = logoBmp;
                                if (IsFocusedItem(item)) RefreshFocusedVisuals(item, crossfade: false);
                            });
                        }
                    }

                    if (string.IsNullOrWhiteSpace(item.Description) && !token.IsCancellationRequested)
                    {
                        var overview = _appInfo.GetOverview(appId);
                        if (overview is null && await _appInfo.EnsureFullDetailsAsync(appId))
                            overview = _appInfo.GetOverview(appId);
                        var filter = _appInfo.GetFilterData(appId);

                        if (overview is not null && !token.IsCancellationRequested)
                        {
                            await Dispatcher.InvokeAsync(() =>
                            {
                                item.Description = overview.ShortDescription ?? "";
                                item.DeveloperLabel = overview.DeveloperLabel ?? "";
                                item.Genres = overview.Genres.ToList();
                                item.YearLabel = filter?.ReleaseYear is { } yr ? yr.ToString() : "";
                                item.ReleaseDateText = filter?.ReleaseDateText ?? "";
                                item.MetacriticScore = filter?.Metacritic;
                                if (IsFocusedItem(item)) RefreshFocusedVisuals(item, crossfade: false);
                            });
                        }
                    }
                });
        }
        catch (OperationCanceledException) { }
    }

    private BigPictureItem? CurrentItem =>
        _visibleItems.Count > 0 && _index >= 0 && _index < _visibleItems.Count ? _visibleItems[_index] : null;

    private bool IsFocusedItem(BigPictureItem item) => ReferenceEquals(CurrentItem, item);

    private void ApplySelection()
    {
        for (int i = 0; i < _visibleItems.Count; i++)
            _visibleItems[i].IsSelected = i == _index;

        if (_visibleItems.Count == 0)
        {
            ShelfCountBadge.Text = "0 games";
            FocusedTitle.Text = $"No games in {ShelfTitleHeading.Text}";
            FocusedMetaLine.Text = "PRESS LB / RB TO SWITCH SHELVES";
            FocusedDescription.Text = "Add favorites, set game statuses, or switch shelves using LB / RB.";
            FocusedTagsWrap.Children.Clear();
            FocusedDeveloperText.Text = "";
            BentoMetacriticBadge.Visibility = Visibility.Collapsed;
            BentoPlaytimeBig.Text = "0";
            BentoPlaytimeUnit.Text = "MIN";
            BentoBackupsCount.Text = "0 Backups";
            return;
        }

        var current = _visibleItems[_index];
        ShelfCountBadge.Text = $"{_index + 1} of {_visibleItems.Count}";
        RefreshFocusedVisuals(current, crossfade: true);

        double cardStride = 202.0;
        double viewportW = CarouselScroller.ActualWidth > 0 ? CarouselScroller.ActualWidth : 1600;
        double leftPad = _index == 0 ? 0 : Math.Max(0, _index * cardStride - (viewportW * 0.22));
        _targetScrollOffset = leftPad;
    }

    private void RefreshFocusedVisuals(BigPictureItem current, bool crossfade)
    {
        FocusedTitle.Text = current.Title;

        var metaParts = new List<string> { $"PLAYTIME: {current.PlaytimeLabel.ToUpperInvariant()}" };
        if (!string.IsNullOrWhiteSpace(current.YearLabel)) metaParts.Add(current.YearLabel);
        if (current.Genres.Count > 0) metaParts.Add(string.Join(" · ", current.Genres.Take(3)).ToUpperInvariant());
        if (current.IsFavorite) metaParts.Add("★ FAVORITE");
        FocusedMetaLine.Text = string.Join("   ·   ", metaParts);

        PlayButtonText.Text = current.SavedEntry is { HasLocalExe: true } ? "Play" : current.SteamAppId.HasValue ? "Play" : "Open";
        FavoriteButtonText.Text = current.IsFavorite ? "Unfavorite" : "Favorite";

        // ── Designer Bento Card 1: Editorial Synopsis ──
        FocusedDescription.Text = string.IsNullOrWhiteSpace(current.Description)
            ? "Press X to open the full console Game Details page to inspect metadata, manage collections, and create save-game snapshots."
            : current.Description;
        FocusedDeveloperText.Text = string.IsNullOrWhiteSpace(current.DeveloperLabel) ? "LIBRARY TITLE" : current.DeveloperLabel.ToUpperInvariant();
        LowerCardHeroArt.Source = current.EffectiveHero;
        BentoReleaseText.Text = !string.IsNullOrWhiteSpace(current.ReleaseDateText)
            ? $"RELEASED {current.ReleaseDateText.ToUpperInvariant()}"
            : (!string.IsNullOrWhiteSpace(current.YearLabel) ? $"RELEASED {current.YearLabel}" : "");

        if (current.MetacriticScore is { } mc and > 0)
        {
            BentoMetacriticValue.Text = mc.ToString();
            BentoMetacriticBadge.Visibility = Visibility.Visible;
        }
        else
        {
            BentoMetacriticBadge.Visibility = Visibility.Collapsed;
        }

        FocusedTagsWrap.Children.Clear();
        foreach (string tag in current.Genres.Take(4))
            FocusedTagsWrap.Children.Add(BuildGenrePill(tag));

        // ── Designer Bento Card 2: Big Typographic Playtime & Status ──
        if (current.PlaytimeMinutes >= 60)
        {
            BentoPlaytimeBig.Text = (current.PlaytimeMinutes / 60.0).ToString("0.0", CultureInfo.InvariantCulture);
            BentoPlaytimeUnit.Text = "HRS";
        }
        else
        {
            BentoPlaytimeBig.Text = Math.Round(current.PlaytimeMinutes).ToString(CultureInfo.InvariantCulture);
            BentoPlaytimeUnit.Text = "MIN";
        }
        BentoAddedText.Text = $"Added {current.AddedAt:MMM d, yyyy}";
        BentoStatusLabel.Text = current.Status.Equals("None", StringComparison.OrdinalIgnoreCase)
            ? "Status: Unset"
            : $"Status: {current.Status}";

        // ── Designer Bento Card 3: Save Vault Summary ──
        var snaps = _saveBackups.ListBackups(current.GameKey);
        BentoBackupsCount.Text = snaps.Count == 1 ? "1 Snapshot" : $"{snaps.Count} Snapshots";
        BentoSaveStatusHint.Text = snaps.Count > 0
            ? $"Latest: {snaps[0].CreatedLabel} ({snaps[0].SizeLabel})"
            : "No backups yet — protect your progress in one click.";

        // Keep native Console Detail overlay synced if open!
        if (_isDetailModeOpen) PopulateDetailOverlay(current);

        // Dual-layer silky crossfade hero backdrop
        ImageSource? nextHero = current.EffectiveHero;
        if (nextHero is null) return;

        var incoming = _heroLayerToggle ? HeroBackdropA : HeroBackdropB;
        var outgoing = _heroLayerToggle ? HeroBackdropB : HeroBackdropA;
        if (ReferenceEquals(outgoing.Source, nextHero)) return;

        _heroLayerToggle = !_heroLayerToggle;
        incoming.Source = nextHero;
        Panel.SetZIndex(incoming, 2);
        Panel.SetZIndex(outgoing, 1);

        if (crossfade && !MotionHelper.ReduceAnimations)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            incoming.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.56, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
            outgoing.BeginAnimation(OpacityProperty, new DoubleAnimation(outgoing.Opacity, 0, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
            HeroScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.07, 1.03, TimeSpan.FromMilliseconds(720)) { EasingFunction = ease });
            HeroScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.07, 1.03, TimeSpan.FromMilliseconds(720)) { EasingFunction = ease });
        }
        else
        {
            incoming.Opacity = 0.56;
            outgoing.Opacity = 0;
        }
    }

    // ═══════════════════════════════════════════════════════════════════
    // NATIVE BIG PICTURE CONSOLE GAME DETAILS (STAYS INSIDE BIG PICTURE!)
    // ═══════════════════════════════════════════════════════════════════

    private void OpenConsoleDetailOverlay()
    {
        var current = CurrentItem;
        if (current is null) return;

        _audio.Play(ConsoleSfx.Confirm, gain: 0.85f);
        _isDetailModeOpen = true;
        PopulateDetailOverlay(current);
        ConsoleDetailOverlay.Visibility = Visibility.Visible;

        if (!MotionHelper.ReduceAnimations)
        {
            var ease = new QuarticEase { EasingMode = EasingMode.EaseOut };
            ConsoleDetailOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            DetailSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });
        }
        else
        {
            ConsoleDetailOverlay.Opacity = 1;
            DetailSlide.Y = 0;
        }
    }

    private void CloseConsoleDetailOverlay()
    {
        if (!_isDetailModeOpen) return;
        _audio.Play(ConsoleSfx.Cancel, gain: 0.80f);
        _isDetailModeOpen = false;
        ConsoleDetailOverlay.Visibility = Visibility.Collapsed;
        Focus();
        Keyboard.Focus(this);
    }

    private void PopulateDetailOverlay(BigPictureItem item)
    {
        DetailHeroImage.Source = item.EffectiveHero;
        DetailPosterImage.Source = item.Poster ?? item.Hero;

        if (item.Logo is not null)
        {
            DetailLogoImage.Source = item.Logo;
            DetailLogoImage.Visibility = Visibility.Visible;
            DetailTitleText.Visibility = Visibility.Collapsed;
        }
        else
        {
            DetailLogoImage.Visibility = Visibility.Collapsed;
            DetailTitleText.Text = item.Title;
            DetailTitleText.Visibility = Visibility.Visible;
        }

        DetailPlaytimeChip.Text = $"⏱ {item.PlaytimeLabel}";
        DetailReleaseChipText.Text = !string.IsNullOrWhiteSpace(item.ReleaseDateText) ? item.ReleaseDateText : item.YearLabel;
        DetailReleaseChip.Visibility = string.IsNullOrWhiteSpace(DetailReleaseChipText.Text) ? Visibility.Collapsed : Visibility.Visible;

        if (item.MetacriticScore is { } mc and > 0)
        {
            DetailMetacriticText.Text = $"Metacritic {mc}";
            DetailMetacriticChip.Visibility = Visibility.Visible;
        }
        else DetailMetacriticChip.Visibility = Visibility.Collapsed;

        DetailStudioText.Text = item.DeveloperLabel;
        DetailStudioChip.Visibility = string.IsNullOrWhiteSpace(item.DeveloperLabel) ? Visibility.Collapsed : Visibility.Visible;

        DetailPlayBtnText.Text = item.SavedEntry is { HasLocalExe: true } ? "Play" : item.SteamAppId.HasValue ? "Play on Steam" : "Play";
        DetailFavBtnText.Text = item.IsFavorite ? "★ Favorited" : "Favorite";
        DetailStatusBtnText.Text = item.Status.Equals("None", StringComparison.OrdinalIgnoreCase)
            ? "Status: Unset"
            : $"Status: {item.Status}";

        DetailFullDescription.Text = string.IsNullOrWhiteSpace(item.Description)
            ? "No store description cached yet for this title."
            : item.Description;

        DetailGenresWrap.Children.Clear();
        foreach (string g in item.Genres)
            DetailGenresWrap.Children.Add(BuildGenrePill(g));

        // Interactive collection toggle pills right inside Console Game Details
        DetailCollectionsWrap.Children.Clear();
        foreach (string col in _settings.GetCustomCollections())
        {
            bool member = item.Collections.Contains(col, StringComparer.OrdinalIgnoreCase);
            var pill = new Button
            {
                Content = member ? $"✓ {col}" : $"+ {col}",
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(14, 7, 14, 7),
                Style = (Style)FindResource("DeckGlassButton"),
                BorderBrush = new SolidColorBrush(member ? Color.FromRgb(0x34, 0xD3, 0x99) : Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
                Foreground = new SolidColorBrush(member ? Color.FromRgb(0x6E, 0xE7, 0xB7) : Color.FromRgb(0xE4, 0xE4, 0xE7)),
            };
            string colCopy = col;
            pill.Click += (_, _) =>
            {
                ToggleCollectionMembership(item, colCopy);
                PopulateDetailOverlay(item);
            };
            DetailCollectionsWrap.Children.Add(pill);
        }

        // Save backups list
        string? customSave = item.SteamAppId.HasValue
            ? _settings.GetGameMeta(item.GameKey).CustomSavePath
            : item.SavedEntry?.CustomSavePath;
        string? detectedSave = _saveBackups.DetectSaveFolder(item.Title, item.SteamAppId, customSave);
        DetailSavePathLabel.Text = detectedSave ?? "Save folder not auto-detected yet — Backup Now will prompt once.";

        var snaps = _saveBackups.ListBackups(item.GameKey);
        DetailBackupsList.ItemsSource = snaps;
        DetailNoBackupsText.Visibility = snaps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToggleCollectionMembership(BigPictureItem item, string collection)
    {
        bool existed = item.Collections.Contains(collection, StringComparer.OrdinalIgnoreCase);
        if (existed)
            item.Collections.RemoveAll(c => c.Equals(collection, StringComparison.OrdinalIgnoreCase));
        else
            item.Collections.Add(collection);

        if (item.SteamAppId.HasValue)
            _settings.UpdateGameMeta(item.GameKey, m => m.Collections = item.Collections.ToList());
        else if (item.SavedEntry is { } saved)
        {
            saved.Collections = item.Collections.ToList();
            _settings.AddOrUpdateSavedRepack(saved);
        }

        _audio.Play(existed ? ConsoleSfx.FavoriteOff : ConsoleSfx.FavoriteOn, gain: 0.75f);
    }

    private static Border BuildGenrePill(string tag) => new()
    {
        Margin = new Thickness(0, 0, 6, 6),
        Padding = new Thickness(10, 4, 10, 4),
        Background = new SolidColorBrush(Color.FromArgb(0x28, 0x10, 0xB9, 0x81)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x10, 0xB9, 0x81)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Child = new TextBlock
        {
            Text = tag,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xB7)),
        },
    };

    // ── Actions & Navigation ─────────────────────────────────────────

    private void Move(int delta)
    {
        if (_visibleItems.Count == 0) return;
        _index = (_index + delta + _visibleItems.Count) % _visibleItems.Count;
        _audio.Play(delta < 0 ? ConsoleSfx.NavLeft : ConsoleSfx.NavRight, gain: 0.72f);
        ApplySelection();
    }

    private void SwitchShelf(int delta)
    {
        int cur = Array.IndexOf(ShelfOrder, _activeShelf);
        if (cur < 0) cur = 0;
        int next = (cur + delta + ShelfOrder.Length) % ShelfOrder.Length;
        _audio.Play(delta > 0 ? ConsoleSfx.ShelfRight : ConsoleSfx.ShelfLeft, gain: 0.80f);
        ApplyShelfFilter(ShelfOrder[next]);
    }

    private void PlayCurrent()
    {
        var current = CurrentItem;
        if (current is null) return;

        // Prevent accidental double-launches from rapid A presses while a game is booting
        if ((DateTime.UtcNow - _lastLaunchUtc).TotalSeconds < 3.0)
            return;
        _lastLaunchUtc = DateTime.UtcNow;

        _audio.Play(ConsoleSfx.Confirm, gain: 0.90f);

        if (current.SavedEntry is { HasLocalExe: true } saved)
        {
            var (ok, msg) = _playtime.LaunchTrackedGame(saved);
            _toast.Show(ok ? "Launching Game" : "Launch Failed", msg, error: !ok);
            return;
        }

        if (current.SteamAppId is { } appId)
        {
            SteamService.OpenUrl($"steam://rungameid/{appId}");
            _toast.Show("Launching via Steam", current.Title);
            return;
        }

        OpenConsoleDetailOverlay();
    }

    private void ToggleFavoriteCurrent()
    {
        var current = CurrentItem;
        if (current is null) return;
        current.IsFavorite = !current.IsFavorite;
        _audio.Play(current.IsFavorite ? ConsoleSfx.FavoriteOn : ConsoleSfx.FavoriteOff, gain: 0.85f);

        if (current.SteamAppId is { } id)
            _settings.UpdateGameMeta($"steam:{id}", m => m.IsFavorite = current.IsFavorite);
        else if (current.SavedEntry is { } saved)
        {
            saved.IsFavorite = current.IsFavorite;
            _settings.AddOrUpdateSavedRepack(saved);
        }

        if (!_isDetailModeOpen && _activeShelf == "Favorites" && !current.IsFavorite)
            ApplyShelfFilter("Favorites");
        else
            RefreshFocusedVisuals(current, crossfade: false);
    }

    private void CycleStatusCurrent()
    {
        var current = CurrentItem;
        if (current is null) return;

        int curIdx = Array.FindIndex(StatusCycleOrder, s => s.Equals(current.Status, StringComparison.OrdinalIgnoreCase));
        string next = StatusCycleOrder[(curIdx + 1) % StatusCycleOrder.Length];
        current.Status = next;
        _audio.Play(ConsoleSfx.ShelfRight, gain: 0.72f);

        if (current.SteamAppId is { } id)
            _settings.UpdateGameMeta($"steam:{id}", m => m.Status = next);
        else if (current.SavedEntry is { } saved)
        {
            saved.Status = next;
            _settings.AddOrUpdateSavedRepack(saved);
        }

        RefreshFocusedVisuals(current, crossfade: false);
    }

    private async Task QuickBackupSaveCurrentAsync()
    {
        var current = CurrentItem;
        if (current is null) return;

        string? customSave = current.SteamAppId.HasValue
            ? _settings.GetGameMeta(current.GameKey).CustomSavePath
            : current.SavedEntry?.CustomSavePath;

        string? folder = _saveBackups.DetectSaveFolder(current.Title, current.SteamAppId, customSave);
        if (folder is null)
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = $"Select save-game folder for {current.Title}",
                UseDescriptionForTitle = true,
            };
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrWhiteSpace(dlg.SelectedPath))
                return;
            folder = dlg.SelectedPath;
            if (current.SteamAppId.HasValue)
                _settings.UpdateGameMeta(current.GameKey, m => m.CustomSavePath = folder);
            else if (current.SavedEntry is { } saved)
            {
                saved.CustomSavePath = folder;
                _settings.AddOrUpdateSavedRepack(saved);
            }
        }

        var (ok, msg, _) = await _saveBackups.CreateBackupAsync(current.GameKey, current.Title, folder);
        _audio.Play(ok ? ConsoleSfx.Confirm : ConsoleSfx.Cancel, gain: 0.85f);
        _toast.Show(ok ? $"Save Backed Up — {current.Title}" : "Backup Failed", msg, error: !ok);
        RefreshFocusedVisuals(current, crossfade: false);
    }

    private void Surprise()
    {
        if (_visibleItems.Count <= 1) return;
        int next;
        do { next = Random.Shared.Next(_visibleItems.Count); } while (next == _index);
        _index = next;
        _audio.Play(ConsoleSfx.Surprise, gain: 0.85f);
        ApplySelection();
    }

    private void ExitBigPicture()
    {
        _audio.Play(ConsoleSfx.Cancel, gain: 0.80f);
        Deactivate();
        ExitRequested?.Invoke();
    }

    private void OnGamepadAction(GamepadButtonAction action)
    {
        if (!IsVisible || !_gamepad.IsAppForeground) return;
        if (IntroOverlay.Visibility == Visibility.Visible)
        {
            IntroOverlay.Skip();
            return;
        }

        if (_isDetailModeOpen)
        {
            switch (action)
            {
                case GamepadButtonAction.Confirm: PlayCurrent(); break;
                case GamepadButtonAction.Details: _ = QuickBackupSaveCurrentAsync(); break;
                case GamepadButtonAction.Favorite: ToggleFavoriteCurrent(); break;
                case GamepadButtonAction.TabNext: CycleStatusCurrent(); break;
                case GamepadButtonAction.Cancel: CloseConsoleDetailOverlay(); break;
            }
            return;
        }

        switch (action)
        {
            case GamepadButtonAction.Left: Move(-1); break;
            case GamepadButtonAction.Right: Move(1); break;
            case GamepadButtonAction.TabPrev: SwitchShelf(-1); break;
            case GamepadButtonAction.TabNext: SwitchShelf(1); break;
            case GamepadButtonAction.Confirm: PlayCurrent(); break;
            case GamepadButtonAction.Details: OpenConsoleDetailOverlay(); break;
            case GamepadButtonAction.Favorite: ToggleFavoriteCurrent(); break;
            case GamepadButtonAction.Surprise: Surprise(); break;
            case GamepadButtonAction.Cancel: ExitBigPicture(); break;
        }
    }

    private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (IntroOverlay.Visibility == Visibility.Visible)
        {
            IntroOverlay.Skip();
            e.Handled = true;
            return;
        }

        if (_isDetailModeOpen)
        {
            switch (e.Key)
            {
                case Key.Enter or Key.Space: PlayCurrent(); e.Handled = true; break;
                case Key.X: _ = QuickBackupSaveCurrentAsync(); e.Handled = true; break;
                case Key.Y or Key.F: ToggleFavoriteCurrent(); e.Handled = true; break;
                case Key.E or Key.Tab: CycleStatusCurrent(); e.Handled = true; break;
                case Key.Escape or Key.Back: CloseConsoleDetailOverlay(); e.Handled = true; break;
            }
            return;
        }

        switch (e.Key)
        {
            case Key.Left or Key.A: Move(-1); e.Handled = true; break;
            case Key.Right or Key.D: Move(1); e.Handled = true; break;
            case Key.Q: SwitchShelf(-1); e.Handled = true; break;
            case Key.E or Key.Tab: SwitchShelf(1); e.Handled = true; break;
            case Key.Enter or Key.Space: PlayCurrent(); e.Handled = true; break;
            case Key.X: OpenConsoleDetailOverlay(); e.Handled = true; break;
            case Key.Y or Key.F: ToggleFavoriteCurrent(); e.Handled = true; break;
            case Key.R: Surprise(); e.Handled = true; break;
            case Key.M:
                _audio.IsMuted = !_audio.IsMuted;
                UpdateAudioVisuals();
                e.Handled = true;
                break;
            case Key.Escape or Key.Back:
                ExitBigPicture();
                e.Handled = true;
                break;
        }
    }

    private void Root_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (IntroOverlay.Visibility == Visibility.Visible || _isDetailModeOpen) return;
        Move(e.Delta < 0 ? 1 : -1);
        e.Handled = true;
    }

    private void Card_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: BigPictureItem item })
        {
            int idx = _visibleItems.IndexOf(item);
            if (idx >= 0)
            {
                if (idx == _index) PlayCurrent();
                else
                {
                    int delta = idx - _index;
                    _index = idx;
                    _audio.Play(delta < 0 ? ConsoleSfx.NavLeft : ConsoleSfx.NavRight, gain: 0.72f);
                    ApplySelection();
                }
            }
        }
    }

    private void ShelfTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string shelf })
        {
            _audio.Play(ConsoleSfx.ShelfRight, gain: 0.78f);
            ApplyShelfFilter(shelf);
        }
    }

    private void LowerTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tab })
        {
            _audio.Play(ConsoleSfx.NavRight, gain: 0.65f);
            SwitchLowerTab(tab);
        }
    }

    private void ToggleAudio_Click(object sender, RoutedEventArgs e)
    {
        _audio.IsMuted = !_audio.IsMuted;
        UpdateAudioVisuals();
        if (!_audio.IsMuted) _audio.Play(ConsoleSfx.NavRight, gain: 0.7f);
    }

    private void ToggleAmbient_Click(object sender, RoutedEventArgs e)
    {
        _audio.IsAmbientEnabled = !_audio.IsAmbientEnabled;
        UpdateAudioVisuals();
        _audio.Play(ConsoleSfx.NavRight, gain: 0.7f);
    }

    private void PlayFocused_Click(object sender, RoutedEventArgs e) => PlayCurrent();
    private void DetailsFocused_Click(object sender, RoutedEventArgs e) => OpenConsoleDetailOverlay();
    private void CloseDetailOverlay_Click(object sender, RoutedEventArgs e) => CloseConsoleDetailOverlay();
    private void ToggleFavorite_Click(object sender, RoutedEventArgs e) => ToggleFavoriteCurrent();
    private void CycleStatus_Click(object sender, RoutedEventArgs e) => CycleStatusCurrent();
    private void QuickBackupSave_Click(object sender, RoutedEventArgs e) => _ = QuickBackupSaveCurrentAsync();
    private void Surprise_Click(object sender, RoutedEventArgs e) => Surprise();
    private void Exit_Click(object sender, RoutedEventArgs e) => ExitBigPicture();

    private void DetailStorePage_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentItem?.SteamAppId is { } id)
        {
            _audio.Play(ConsoleSfx.Confirm, gain: 0.8f);
            SteamService.OpenUrl($"steam://store/{id}");
        }
    }

    private async void RestoreDetailBackup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SaveBackupSnapshot snap }) return;
        var (ok, msg) = await _saveBackups.RestoreBackupAsync(snap);
        _audio.Play(ok ? ConsoleSfx.Confirm : ConsoleSfx.Cancel, gain: 0.85f);
        _toast.Show(ok ? "Save Restored" : "Restore Failed", msg, error: !ok);
    }

    private static ImageSource? LoadFrozen(string path, int decodeWidth)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    private static ImageSource? LoadRemoteFrozen(string url)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(url, UriKind.Absolute);
            bmp.EndInit();
            if (bmp.CanFreeze) bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}
