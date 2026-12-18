using System.Windows;
using System.Windows.Controls;
using Wpf.Ui;
using Wpf.Ui.Controls;

namespace LuaToolsGui.Services;

/// <summary>
/// App-wide toast feedback wired to SettingsService (enable toggle, position, duration).
/// Safe to call from any thread.
/// </summary>
public class ToastService
{
    private readonly SnackbarService _snackbar = new();
    private readonly SettingsService? _settings;
    private SnackbarPresenter? _presenter;

    public ToastService(SettingsService? settings = null)
    {
        _settings = settings;
        if (_settings is not null)
            _settings.SettingChanged += OnSettingChanged;
    }

    /// <summary>Wire the presenter that hosts the toasts (called once after the window is built).</summary>
    public void Attach(SnackbarPresenter presenter)
    {
        _presenter = presenter;
        _snackbar.SetSnackbarPresenter(presenter);
        ApplyPosition();
    }

    private void OnSettingChanged(string prop)
    {
        if (prop is nameof(SettingsService.ToastPosition) or "*")
            ApplyPosition();
    }

    public void ApplyPosition()
    {
        if (_presenter is null) return;
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;

        void Update()
        {
            string pos = _settings?.ToastPosition ?? "BottomRight";
            (_presenter.HorizontalAlignment, _presenter.VerticalAlignment, _presenter.Margin) = pos switch
            {
                "BottomLeft" => (HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(24, 0, 0, 18)),
                "TopRight" => (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 18, 24, 0)),
                "TopLeft" => (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(24, 18, 0, 0)),
                _ => (HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, 24, 18)),
            };
        }

        if (dispatcher.CheckAccess()) Update();
        else dispatcher.Invoke(Update);
    }

    /// <summary>Show a transient toast (auto-dismiss). Honors EnableToasts + ToastDurationSeconds.</summary>
    public void Show(string title, string message, bool error = false)
    {
        if (_settings is not null && !_settings.EnableToasts && !error) return;
        if (_settings is not null && error && !_settings.EnableToasts && !_settings.NotifyDownloadFailed) return;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;

        int seconds = _settings?.ToastDurationSeconds ?? 3;
        void Post() => _snackbar.Show(
            title, message,
            error ? ControlAppearance.Caution : ControlAppearance.Secondary,
            null,
            TimeSpan.FromSeconds(seconds));

        if (dispatcher.CheckAccess()) Post();
        else dispatcher.Invoke(Post);
    }

    /// <summary>Show a persistent toast with an action button (e.g. restart for language/update).</summary>
    public void ShowAction(string title, string message, string actionLabel, Action onAction, bool error = false)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;

        void Post()
        {
            if (_presenter is null) return;
            var bar = new Snackbar(_presenter)
            {
                Title = title,
                Appearance = error ? ControlAppearance.Caution : ControlAppearance.Secondary,
                Icon = new SymbolIcon(SymbolRegular.ArrowSync24),
                Timeout = TimeSpan.FromDays(1),
                IsCloseButtonEnabled = true,
            };

            var actionBtn = new Wpf.Ui.Controls.Button
            {
                Content = actionLabel,
                Appearance = ControlAppearance.Primary,
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            actionBtn.Click += (_, _) => onAction();

            bar.Content = new StackPanel
            {
                Children =
                {
                    new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                    actionBtn,
                },
            };
            bar.Show();
        }

        if (dispatcher.CheckAccess()) Post();
        else dispatcher.Invoke(Post);
    }
}
