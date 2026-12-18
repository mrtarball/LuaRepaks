using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using LuaToolsGui.Services;

namespace LuaToolsGui.Views;

/// <summary>
/// Cinematic procedural vector console boot sequence derived directly from the LuaRepaks emblem:
/// traces the emerald origami crescent, assembles the 3 isometric cube faces, drops the precision
/// arrow into lock-in with dual shockwave ripples, drifts 44 PlayStation-style stardust particles,
/// and dissolves seamlessly into Big Picture home.
/// </summary>
public partial class BigPictureIntroOverlay : UserControl
{
    private sealed class BokehParticle
    {
        public required Ellipse Visual;
        public double X;
        public double Y;
        public double SpeedY;
        public double Phase;
        public double DriftAmp;
        public double BaseOpacity;
    }

    private readonly List<BokehParticle> _particles = [];
    private readonly Stopwatch _clock = new();
    private CancellationTokenSource? _sequenceCts;
    private bool _running;

    public event Action? Completed;

    public BigPictureIntroOverlay()
    {
        InitializeComponent();
    }

    public void Play(ConsoleAudioService audio)
    {
        StopAndCleanup();

        if (MotionHelper.ReduceAnimations)
        {
            Visibility = Visibility.Collapsed;
            Completed?.Invoke();
            return;
        }

        Visibility = Visibility.Visible;
        Opacity = 1;
        IntroRoot.Opacity = 1;
        RootZoom.ScaleX = 1;
        RootZoom.ScaleY = 1;

        ResetVisuals();
        SpawnParticles();
        _clock.Restart();
        _running = true;
        CompositionTarget.Rendering += OnRenderParticles;

        // Play synchronized PlayStation-inspired sub-bass + glass shimmer boot chord!
        audio.Play(ConsoleSfx.Intro, gain: 0.92f);

        RunChoreography();

        _sequenceCts = new CancellationTokenSource();
        var ct = _sequenceCts.Token;
        _ = Task.Delay(2650, ct).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            Dispatcher.Invoke(Finish);
        });
    }

    public void Skip()
    {
        if (!_running && Visibility != Visibility.Visible) return;
        Finish();
    }

    private void Finish()
    {
        StopAndCleanup();
        Visibility = Visibility.Collapsed;
        Completed?.Invoke();
    }

    private void StopAndCleanup()
    {
        _sequenceCts?.Cancel();
        _sequenceCts?.Dispose();
        _sequenceCts = null;
        if (_running)
        {
            _running = false;
            CompositionTarget.Rendering -= OnRenderParticles;
        }
    }

    private void ResetVisuals()
    {
        CoreBloom.BeginAnimation(OpacityProperty, null);
        CoreBloom.Opacity = 0;
        BloomScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        BloomScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        BloomScale.ScaleX = 0.45;
        BloomScale.ScaleY = 0.45;

        CrescentStrokePath.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        CrescentStrokePath.BeginAnimation(OpacityProperty, null);
        CrescentStrokePath.StrokeDashOffset = 780;
        CrescentStrokePath.Opacity = 1;

        CrescentFillPath.BeginAnimation(OpacityProperty, null);
        CrescentFillPath.Opacity = 0;

        CubeLeftFace.BeginAnimation(OpacityProperty, null);
        CubeLeftFace.Opacity = 0;
        CubeLeftShift.BeginAnimation(TranslateTransform.XProperty, null);
        CubeLeftShift.BeginAnimation(TranslateTransform.YProperty, null);
        CubeLeftShift.X = -42; CubeLeftShift.Y = 30;

        CubeRightFace.BeginAnimation(OpacityProperty, null);
        CubeRightFace.Opacity = 0;
        CubeRightShift.BeginAnimation(TranslateTransform.XProperty, null);
        CubeRightShift.BeginAnimation(TranslateTransform.YProperty, null);
        CubeRightShift.X = 42; CubeRightShift.Y = 30;

        CubeTopFace.BeginAnimation(OpacityProperty, null);
        CubeTopFace.Opacity = 0;
        CubeTopShift.BeginAnimation(TranslateTransform.YProperty, null);
        CubeTopShift.Y = -42;

        ArrowPath.BeginAnimation(OpacityProperty, null);
        ArrowPath.Opacity = 0;
        ArrowShift.BeginAnimation(TranslateTransform.YProperty, null);
        ArrowShift.Y = -68;

        ShockwaveA.BeginAnimation(OpacityProperty, null);
        ShockwaveA.Opacity = 0;
        ShockwaveAScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        ShockwaveAScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        ShockwaveAScale.ScaleX = 0.7; ShockwaveAScale.ScaleY = 0.7;

        ShockwaveB.BeginAnimation(OpacityProperty, null);
        ShockwaveB.Opacity = 0;
        ShockwaveBScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        ShockwaveBScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        ShockwaveBScale.ScaleX = 0.7; ShockwaveBScale.ScaleY = 0.7;

        OuterOrbit.BeginAnimation(OpacityProperty, null);
        OuterOrbit.Opacity = 0;
        InnerOrbit.BeginAnimation(OpacityProperty, null);
        InnerOrbit.Opacity = 0;

        HorizonLine.BeginAnimation(OpacityProperty, null);
        HorizonLine.Opacity = 0;
        HorizonScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        HorizonScale.ScaleX = 0.05;

        WordmarkPanel.BeginAnimation(OpacityProperty, null);
        WordmarkPanel.Opacity = 0;
        WordmarkShift.BeginAnimation(TranslateTransform.YProperty, null);
        WordmarkShift.Y = 18;

        IntroRoot.BeginAnimation(OpacityProperty, null);
        RootZoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        RootZoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    private void RunChoreography()
    {
        var easeOutQuart = new QuarticEase { EasingMode = EasingMode.EaseOut };
        var easeOutExpo = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
        var easeInOut = new CubicEase { EasingMode = EasingMode.EaseInOut };

        // 0.00s — Core aurora bloom + orbital rings awaken
        Anim(CoreBloom, OpacityProperty, 0, 0.92, 0.05, 0.95, easeOutQuart);
        Anim(BloomScale, ScaleTransform.ScaleXProperty, 0.45, 1.12, 0.05, 1.35, easeOutExpo);
        Anim(BloomScale, ScaleTransform.ScaleYProperty, 0.45, 1.12, 0.05, 1.35, easeOutExpo);

        Anim(OuterOrbit, OpacityProperty, 0, 0.85, 0.15, 0.75, easeOutQuart);
        Anim(OuterOrbitScale, ScaleTransform.ScaleXProperty, 0.82, 1.0, 0.15, 0.95, easeOutExpo);
        Anim(OuterOrbitScale, ScaleTransform.ScaleYProperty, 0.82, 1.0, 0.15, 0.95, easeOutExpo);
        Anim(OuterOrbitAngle, RotateTransform.AngleProperty, -28, 16, 0.10, 2.5, easeInOut);

        Anim(InnerOrbit, OpacityProperty, 0, 0.70, 0.25, 0.75, easeOutQuart);
        Anim(InnerOrbitScale, ScaleTransform.ScaleXProperty, 1.18, 1.0, 0.25, 0.95, easeOutExpo);
        Anim(InnerOrbitScale, ScaleTransform.ScaleYProperty, 1.18, 1.0, 0.25, 0.95, easeOutExpo);
        Anim(InnerOrbitAngle, RotateTransform.AngleProperty, 24, -18, 0.20, 2.5, easeInOut);

        // 0.18s — Outer Crescent-Hexagon laser trace, then solid emerald gradient fill
        Anim(CrescentStrokePath, Shape.StrokeDashOffsetProperty, 780, 0, 0.18, 0.85, easeOutQuart);
        Anim(CrescentFillPath, OpacityProperty, 0, 1, 0.65, 0.45, easeOutQuart);
        Anim(CrescentStrokePath, OpacityProperty, 1, 0.25, 0.90, 0.40, easeOutQuart);

        // 0.48s — Exploded 3D Isometric Cube Assembly (Left, Right, Top glide into precision lock)
        Anim(CubeLeftFace, OpacityProperty, 0, 1, 0.48, 0.45, easeOutQuart);
        Anim(CubeLeftShift, TranslateTransform.XProperty, -42, 0, 0.48, 0.56, easeOutExpo);
        Anim(CubeLeftShift, TranslateTransform.YProperty, 30, 0, 0.48, 0.56, easeOutExpo);

        Anim(CubeRightFace, OpacityProperty, 0, 1, 0.56, 0.45, easeOutQuart);
        Anim(CubeRightShift, TranslateTransform.XProperty, 42, 0, 0.56, 0.56, easeOutExpo);
        Anim(CubeRightShift, TranslateTransform.YProperty, 30, 0, 0.56, 0.56, easeOutExpo);

        Anim(CubeTopFace, OpacityProperty, 0, 1, 0.64, 0.45, easeOutQuart);
        Anim(CubeTopShift, TranslateTransform.YProperty, -42, 0, 0.64, 0.54, easeOutExpo);

        // 0.82s — Precision Arrow drops into cube notch -> dual shockwave ripples!
        Anim(ArrowPath, OpacityProperty, 0, 1, 0.82, 0.30, easeOutQuart);
        Anim(ArrowShift, TranslateTransform.YProperty, -68, 0, 0.82, 0.42, easeOutExpo);

        // 1.02s — Lock-in shockwave ripples A & B
        Anim(ShockwaveA, OpacityProperty, 0.85, 0, 1.02, 0.85, easeOutQuart);
        Anim(ShockwaveAScale, ScaleTransform.ScaleXProperty, 0.72, 2.35, 1.02, 0.88, easeOutExpo);
        Anim(ShockwaveAScale, ScaleTransform.ScaleYProperty, 0.72, 2.35, 1.02, 0.88, easeOutExpo);

        Anim(ShockwaveB, OpacityProperty, 0.65, 0, 1.12, 0.95, easeOutQuart);
        Anim(ShockwaveBScale, ScaleTransform.ScaleXProperty, 0.72, 2.95, 1.12, 0.98, easeOutExpo);
        Anim(ShockwaveBScale, ScaleTransform.ScaleYProperty, 0.72, 2.95, 1.12, 0.98, easeOutExpo);

        // 1.12s — Horizon light beam + Wordmark glide up
        Anim(HorizonLine, OpacityProperty, 0, 0.95, 1.10, 0.35, easeOutQuart);
        Anim(HorizonScale, ScaleTransform.ScaleXProperty, 0.05, 1.0, 1.10, 0.58, easeOutExpo);

        Anim(WordmarkPanel, OpacityProperty, 0, 1, 1.18, 0.48, easeOutQuart);
        Anim(WordmarkShift, TranslateTransform.YProperty, 18, 0, 1.18, 0.54, easeOutExpo);

        // 2.08s — Seamless camera push-through dissolve into Steam Deck Home!
        Anim(IntroRoot, OpacityProperty, 1, 0, 2.08, 0.54, easeInOut);
        Anim(RootZoom, ScaleTransform.ScaleXProperty, 1.0, 1.08, 2.08, 0.54, easeInOut);
        Anim(RootZoom, ScaleTransform.ScaleYProperty, 1.0, 1.08, 2.08, 0.54, easeInOut);
    }

    private static void Anim(
        IAnimatable target,
        DependencyProperty prop,
        double from,
        double to,
        double beginSec,
        double durSec,
        IEasingFunction ease)
    {
        var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(durSec))
        {
            BeginTime = TimeSpan.FromSeconds(beginSec),
            EasingFunction = ease,
            FillBehavior = FillBehavior.HoldEnd,
        };
        target.BeginAnimation(prop, a);
    }

    private void SpawnParticles()
    {
        ParticleCanvas.Children.Clear();
        _particles.Clear();

        double w = ActualWidth > 200 ? ActualWidth : 1920;
        double h = ActualHeight > 200 ? ActualHeight : 1080;
        var rng = Random.Shared;

        Color[] palette =
        [
            Color.FromRgb(0x6E, 0xE7, 0xB7),
            Color.FromRgb(0x34, 0xD3, 0x99),
            Color.FromRgb(0x10, 0xB9, 0x81),
            Color.FromRgb(0xA7, 0xF3, 0xD0),
        ];

        for (int i = 0; i < 44; i++)
        {
            double size = 2.0 + rng.NextDouble() * 5.5;
            double opacity = 0.14 + rng.NextDouble() * 0.46;
            var dot = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(palette[rng.Next(palette.Length)]),
                Opacity = opacity,
            };

            double x = rng.NextDouble() * w;
            double y = rng.NextDouble() * h;
            Canvas.SetLeft(dot, x);
            Canvas.SetTop(dot, y);
            ParticleCanvas.Children.Add(dot);

            _particles.Add(new BokehParticle
            {
                Visual = dot,
                X = x,
                Y = y,
                SpeedY = 18.0 + rng.NextDouble() * 44.0,
                Phase = rng.NextDouble() * Math.PI * 2,
                DriftAmp = 8.0 + rng.NextDouble() * 20.0,
                BaseOpacity = opacity,
            });
        }
    }

    private void OnRenderParticles(object? sender, EventArgs e)
    {
        double t = _clock.Elapsed.TotalSeconds;
        double h = ActualHeight > 200 ? ActualHeight : 1080;
        double w = ActualWidth > 200 ? ActualWidth : 1920;

        foreach (var p in _particles)
        {
            double y = (p.Y - p.SpeedY * t) % h;
            if (y < -10) y += h + 20;
            double x = p.X + Math.Sin(t * 1.4 + p.Phase) * p.DriftAmp;
            if (x < 0) x += w;

            Canvas.SetLeft(p.Visual, x);
            Canvas.SetTop(p.Visual, y);
            p.Visual.Opacity = p.BaseOpacity * (0.65 + 0.35 * Math.Sin(t * 2.5 + p.Phase));
        }
    }

    private void Root_ClickToSkip(object sender, MouseButtonEventArgs e) => Skip();
}
