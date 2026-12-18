using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LuaToolsGui.Services;

/// <summary>
/// GPU-composited WPF micro-animations (page entrances, sub-tab switches, slide-in drawers, hero crossfades).
/// Applies a temporary <see cref="BitmapCache"/> only for the duration of each transition so WPF composites
/// the entire view as a single GPU texture quad instead of re-rasterizing complex vector/clip trees every frame,
/// then clears <see cref="UIElement.CacheMode"/> on completion for razor-sharp ClearType text and zero idle VRAM.
/// Every method automatically becomes an instant no-op when <see cref="ReduceAnimations"/> is enabled.
/// </summary>
public static class MotionHelper
{
    public static bool ReduceAnimations { get; set; }

    private const int SmoothFrameRate = 120;

    private static readonly QuarticEase EaseOutQuart;
    private static readonly CubicEase EaseOutCubic;
    private static readonly BitmapCache TransitionCache;

    private static readonly DependencyProperty TransitionGenerationProperty =
        DependencyProperty.RegisterAttached(
            "TransitionGeneration",
            typeof(int),
            typeof(MotionHelper),
            new PropertyMetadata(0));

    static MotionHelper()
    {
        EaseOutQuart = new QuarticEase { EasingMode = EasingMode.EaseOut };
        EaseOutQuart.Freeze();

        EaseOutCubic = new CubicEase { EasingMode = EasingMode.EaseOut };
        EaseOutCubic.Freeze();

        TransitionCache = new BitmapCache
        {
            EnableClearType = true,
            SnapsToDevicePixels = true,
            RenderAtScale = 1.0,
        };
        TransitionCache.Freeze();
    }

    private static int NextGeneration(DependencyObject el)
    {
        int next = (int)el.GetValue(TransitionGenerationProperty) + 1;
        el.SetValue(TransitionGenerationProperty, next);
        return next;
    }

    private static int CurrentGeneration(DependencyObject el) =>
        (int)el.GetValue(TransitionGenerationProperty);

    /// <summary>Immediately stops any active transition on <paramref name="element"/> and releases its GPU cache.</summary>
    public static void CancelTransition(FrameworkElement? element)
    {
        if (element is null) return;
        NextGeneration(element);
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = 1;
        if (element.RenderTransform is TranslateTransform tt && !tt.IsFrozen)
        {
            tt.BeginAnimation(TranslateTransform.XProperty, null);
            tt.BeginAnimation(TranslateTransform.YProperty, null);
            tt.X = 0;
            tt.Y = 0;
        }
        if (ReferenceEquals(element.CacheMode, TransitionCache))
            element.CacheMode = null;
    }

    /// <summary>Snappy, GPU-cached 150ms fade + 8px upward glide for top-level tab/page switches.</summary>
    public static void AnimatePageEnter(FrameworkElement? element) =>
        AnimateSlideFade(element, startOpacity: 0.12, startOffset: 8, horizontal: false, fadeMs: 135, slideMs: 165);

    /// <summary>Ultra-responsive 120ms glide for in-page sub-tabs (Settings sections, Home categories, Catalogue modes).</summary>
    public static void AnimateSubTabEnter(FrameworkElement? element) =>
        AnimateSlideFade(element, startOpacity: 0.18, startOffset: 5, horizontal: false, fadeMs: 110, slideMs: 135);

    /// <summary>Sleek 200ms right-edge slide-in for detail drawers + soft scrim fade.</summary>
    public static void AnimateDrawerOpen(FrameworkElement? scrim, FrameworkElement? panel)
    {
        if (ReduceAnimations)
        {
            CancelTransition(scrim);
            CancelTransition(panel);
            return;
        }

        if (scrim is not null)
        {
            int scrimGen = NextGeneration(scrim);
            scrim.Opacity = 0;
            var scrimFade = CreateAnim(0, 1, 150, EaseOutCubic);
            scrimFade.Completed += (_, _) =>
            {
                if (CurrentGeneration(scrim) != scrimGen) return;
                scrim.BeginAnimation(UIElement.OpacityProperty, null);
                scrim.Opacity = 1;
            };
            scrim.BeginAnimation(UIElement.OpacityProperty, scrimFade, HandoffBehavior.SnapshotAndReplace);
        }

        if (panel is not null)
        {
            AnimateSlideFade(panel, startOpacity: 0.28, startOffset: 48, horizontal: true, fadeMs: 170, slideMs: 210);
        }
    }

    /// <summary>Subtle 200ms crossfade + gentle settle when the Home hero banner changes.</summary>
    public static void AnimateHeroSwap(FrameworkElement? heroContent) =>
        AnimateSlideFade(heroContent, startOpacity: 0.25, startOffset: 12, horizontal: true, fadeMs: 185, slideMs: 205);

    /// <summary>Smooth sidebar expand/collapse glide for Focus Mode.</summary>
    public static void AnimateSidebarWidth(FrameworkElement? sidebar, double targetWidth)
    {
        if (sidebar is null) return;
        if (ReduceAnimations)
        {
            sidebar.BeginAnimation(FrameworkElement.WidthProperty, null);
            sidebar.Width = targetWidth;
            return;
        }

        double current = double.IsNaN(sidebar.Width) ? sidebar.ActualWidth : sidebar.Width;
        var anim = CreateAnim(current, targetWidth, 190, EaseOutQuart);
        sidebar.BeginAnimation(FrameworkElement.WidthProperty, anim, HandoffBehavior.SnapshotAndReplace);
    }

    private static void AnimateSlideFade(
        FrameworkElement? element,
        double startOpacity,
        double startOffset,
        bool horizontal,
        int fadeMs,
        int slideMs)
    {
        if (element is null) return;
        if (ReduceAnimations)
        {
            CancelTransition(element);
            return;
        }

        int gen = NextGeneration(element);
        var transform = EnsureTranslateTransform(element);

        // Stop any stale clocks before seeding the start frame.
        element.BeginAnimation(UIElement.OpacityProperty, null);
        transform.BeginAnimation(horizontal ? TranslateTransform.XProperty : TranslateTransform.YProperty, null);

        // Cache the view as a single GPU texture during the transition so MilCore never re-rasterizes
        // rounded clips, gradients, and text on every intermediate animation frame.
        if (element.CacheMode is null)
            element.CacheMode = TransitionCache;

        element.Opacity = startOpacity;
        if (horizontal) { transform.X = startOffset; transform.Y = 0; }
        else { transform.Y = startOffset; transform.X = 0; }

        void StartClocks()
        {
            if (CurrentGeneration(element) != gen || element.Visibility != Visibility.Visible)
                return;

            var fade = CreateAnim(startOpacity, 1.0, fadeMs, EaseOutCubic);
            var slide = CreateAnim(startOffset, 0.0, slideMs, EaseOutQuart);

            var longest = slideMs >= fadeMs ? slide : fade;
            longest.Completed += (_, _) =>
            {
                if (CurrentGeneration(element) != gen) return;
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.Opacity = 1.0;
                transform.BeginAnimation(horizontal ? TranslateTransform.XProperty : TranslateTransform.YProperty, null);
                transform.X = 0;
                transform.Y = 0;
                if (ReferenceEquals(element.CacheMode, TransitionCache))
                    element.CacheMode = null;
            };

            element.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
            transform.BeginAnimation(
                horizontal ? TranslateTransform.XProperty : TranslateTransform.YProperty,
                slide,
                HandoffBehavior.SnapshotAndReplace);
        }

        // Defer clock start until after WPF finishes layout & first texture upload so frame 0 never skips.
        if (element.Dispatcher is { } disp)
            disp.BeginInvoke(StartClocks, DispatcherPriority.Loaded);
        else
            StartClocks();
    }

    private static DoubleAnimation CreateAnim(double from, double to, int durationMs, IEasingFunction easing)
    {
        var anim = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = easing,
        };
        Timeline.SetDesiredFrameRate(anim, SmoothFrameRate);
        return anim;
    }

    private static TranslateTransform EnsureTranslateTransform(FrameworkElement el)
    {
        if (el.RenderTransform is TranslateTransform existing && !existing.IsFrozen)
            return existing;
        var tt = new TranslateTransform();
        el.RenderTransform = tt;
        return tt;
    }
}
