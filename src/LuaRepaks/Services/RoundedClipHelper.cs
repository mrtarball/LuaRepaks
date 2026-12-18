using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LuaToolsGui.Services;

/// <summary>
/// Attached behavior that truly clips a <see cref="Border"/>'s child content (including <see cref="Image"/>
/// elements using <c>Stretch="UniformToFill"</c>) to the Border's exact inner <see cref="CornerRadius"/>.
/// Standard WPF <c>ClipToBounds="True"</c> only clips to a sharp rectangle, causing image corners to bleed
/// outside rounded borders. Memoizes the last computed clip key per Border so duplicate layout / SizeChanged /
/// visibility notifications are zero-allocation no-ops.
/// </summary>
public static class RoundedClipHelper
{
    public static readonly DependencyProperty ClipContentProperty =
        DependencyProperty.RegisterAttached(
            "ClipContent",
            typeof(bool),
            typeof(RoundedClipHelper),
            new PropertyMetadata(false, OnClipContentChanged));

    public static bool GetClipContent(DependencyObject obj) => (bool)obj.GetValue(ClipContentProperty);
    public static void SetClipContent(DependencyObject obj, bool value) => obj.SetValue(ClipContentProperty, value);

    private readonly record struct ClipKey(
        double X, double Y, double W, double H,
        double Tl, double Tr, double Br, double Bl);

    private static readonly DependencyProperty LastClipKeyProperty =
        DependencyProperty.RegisterAttached(
            "LastClipKey",
            typeof(ClipKey?),
            typeof(RoundedClipHelper),
            new PropertyMetadata(null));

    private static readonly DependencyPropertyDescriptor CornerRadiusDescriptor =
        DependencyPropertyDescriptor.FromProperty(Border.CornerRadiusProperty, typeof(Border));

    private static readonly DependencyPropertyDescriptor BorderThicknessDescriptor =
        DependencyPropertyDescriptor.FromProperty(Border.BorderThicknessProperty, typeof(Border));

    private static void OnClipContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Border border) return;

        if ((bool)e.NewValue)
        {
            border.Loaded += OnBorderLoaded;
            border.Unloaded += OnBorderUnloaded;
            border.SizeChanged += OnBorderSizeChanged;
            border.IsVisibleChanged += OnBorderIsVisibleChanged;
            if (border.IsLoaded)
            {
                AttachDynamicHandlers(border);
                UpdateClip(border);
            }
        }
        else
        {
            DetachAll(border);
            border.ClearValue(LastClipKeyProperty);
            if (border.Child is UIElement child) child.Clip = null;
        }
    }

    private static void OnBorderLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Border border) return;
        AttachDynamicHandlers(border);
        if (border.IsVisible) UpdateClip(border);
    }

    private static void OnBorderUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is Border border) DetachDynamicHandlers(border);
    }

    private static void OnBorderIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Border border && border.IsVisible)
            UpdateClip(border);
    }

    private static void OnBorderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is Border border && border.IsVisible) UpdateClip(border);
    }

    private static void OnChildSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is FrameworkElement { Parent: Border border } && border.IsVisible)
            UpdateClip(border);
    }

    private static void OnBorderPropertyChanged(object? sender, EventArgs e)
    {
        if (sender is Border border && border.IsVisible) UpdateClip(border);
    }

    private static void AttachDynamicHandlers(Border border)
    {
        CornerRadiusDescriptor.RemoveValueChanged(border, OnBorderPropertyChanged);
        CornerRadiusDescriptor.AddValueChanged(border, OnBorderPropertyChanged);
        BorderThicknessDescriptor.RemoveValueChanged(border, OnBorderPropertyChanged);
        BorderThicknessDescriptor.AddValueChanged(border, OnBorderPropertyChanged);

        if (border.Child is FrameworkElement child)
        {
            child.SizeChanged -= OnChildSizeChanged;
            child.SizeChanged += OnChildSizeChanged;
        }
    }

    private static void DetachDynamicHandlers(Border border)
    {
        CornerRadiusDescriptor.RemoveValueChanged(border, OnBorderPropertyChanged);
        BorderThicknessDescriptor.RemoveValueChanged(border, OnBorderPropertyChanged);
        if (border.Child is FrameworkElement child)
            child.SizeChanged -= OnChildSizeChanged;
    }

    private static void DetachAll(Border border)
    {
        border.Loaded -= OnBorderLoaded;
        border.Unloaded -= OnBorderUnloaded;
        border.SizeChanged -= OnBorderSizeChanged;
        border.IsVisibleChanged -= OnBorderIsVisibleChanged;
        DetachDynamicHandlers(border);
    }

    internal static bool UpdateClip(Border border)
    {
        if (border.Child is not FrameworkElement child) return false;

        var bt = border.BorderThickness;
        var pad = border.Padding;
        double insetL = bt.Left + pad.Left;
        double insetT = bt.Top + pad.Top;
        double insetR = bt.Right + pad.Right;
        double insetB = bt.Bottom + pad.Bottom;

        double innerW = Math.Max(0, border.ActualWidth - insetL - insetR);
        double innerH = Math.Max(0, border.ActualHeight - insetT - insetB);
        if (innerW <= 0.5 || innerH <= 0.5) return false;

        // Translate Border's inner content top-left into child's local space (handles overflowing Image UniformToFill!)
        Point origin = new(0, 0);
        try
        {
            if (VisualTreeHelper.GetParent(child) == border)
                origin = border.TranslatePoint(new Point(insetL, insetT), child);
        }
        catch { origin = new Point(0, 0); }

        var cr = border.CornerRadius;
        double tl = Math.Max(0, cr.TopLeft - Math.Max(bt.Left, bt.Top) * 0.5);
        double tr = Math.Max(0, cr.TopRight - Math.Max(bt.Right, bt.Top) * 0.5);
        double br = Math.Max(0, cr.BottomRight - Math.Max(bt.Right, bt.Bottom) * 0.5);
        double bl = Math.Max(0, cr.BottomLeft - Math.Max(bt.Left, bt.Bottom) * 0.5);

        // Quantize to 0.25px so sub-pixel jitter never rebuilds frozen geometry unnecessarily.
        var key = new ClipKey(
            Math.Round(origin.X * 4) * 0.25,
            Math.Round(origin.Y * 4) * 0.25,
            Math.Round(innerW * 4) * 0.25,
            Math.Round(innerH * 4) * 0.25,
            Math.Round(tl * 4) * 0.25,
            Math.Round(tr * 4) * 0.25,
            Math.Round(br * 4) * 0.25,
            Math.Round(bl * 4) * 0.25);

        if (border.GetValue(LastClipKeyProperty) is ClipKey prev && prev == key && child.Clip is not null)
            return false;

        border.SetValue(LastClipKeyProperty, key);
        child.Clip = CreateRoundedClipGeometry(origin.X, origin.Y, innerW, innerH, tl, tr, br, bl);
        return true;
    }

    /// <summary>Build a frozen clip geometry for uniform or per-corner radii at the given offset.</summary>
    internal static Geometry CreateRoundedClipGeometry(
        double x, double y, double w, double h, double tl, double tr, double br, double bl)
    {
        double maxR = Math.Min(w, h) * 0.5;
        tl = Math.Clamp(tl, 0, maxR);
        tr = Math.Clamp(tr, 0, maxR);
        br = Math.Clamp(br, 0, maxR);
        bl = Math.Clamp(bl, 0, maxR);

        if (Math.Abs(tl - tr) < 0.01 && Math.Abs(tl - br) < 0.01 && Math.Abs(tl - bl) < 0.01)
        {
            var rect = new RectangleGeometry(new Rect(x, y, w, h), tl, tl);
            rect.Freeze();
            return rect;
        }

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(new Point(x + tl, y), isFilled: true, isClosed: true);
            ctx.LineTo(new Point(x + w - tr, y), isStroked: false, isSmoothJoin: false);
            if (tr > 0) ctx.ArcTo(new Point(x + w, y + tr), new Size(tr, tr), 0, false, SweepDirection.Clockwise, false, false);
            ctx.LineTo(new Point(x + w, y + h - br), isStroked: false, isSmoothJoin: false);
            if (br > 0) ctx.ArcTo(new Point(x + w - br, y + h), new Size(br, br), 0, false, SweepDirection.Clockwise, false, false);
            ctx.LineTo(new Point(x + bl, y + h), isStroked: false, isSmoothJoin: false);
            if (bl > 0) ctx.ArcTo(new Point(x, y + h - bl), new Size(bl, bl), 0, false, SweepDirection.Clockwise, false, false);
            ctx.LineTo(new Point(x, y + tl), isStroked: false, isSmoothJoin: false);
            if (tl > 0) ctx.ArcTo(new Point(x + tl, y), new Size(tl, tl), 0, false, SweepDirection.Clockwise, false, false);
        }
        geom.Freeze();
        return geom;
    }
}
