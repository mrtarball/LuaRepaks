using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LuaToolsGui.Services;

namespace LuaToolsGui.Views;

/// <summary>
/// Interactive visual HSV color picker with 2D Saturation/Value square, vertical Hue spectrum slider,
/// live Hex box, swatch preview, and WCAG 2.1 contrast readout against dark Hydra surfaces.
/// </summary>
public partial class ColorPickerControl : UserControl
{
    public static readonly DependencyProperty SelectedHexProperty =
        DependencyProperty.Register(
            nameof(SelectedHex),
            typeof(string),
            typeof(ColorPickerControl),
            new FrameworkPropertyMetadata("#10B981", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedHexChanged));

    public string SelectedHex
    {
        get => (string)GetValue(SelectedHexProperty);
        set => SetValue(SelectedHexProperty, value);
    }

    private double _hue = 160;
    private double _sat = 0.91;
    private double _val = 0.73;
    private bool _draggingSv;
    private bool _draggingHue;
    private bool _updatingUi;

    private static readonly SolidColorBrush ContrastGoodBrush = CreateFrozen(0x34, 0xD3, 0x99);
    private static readonly SolidColorBrush ContrastMidBrush = CreateFrozen(0xFB, 0xBF, 0x24);
    private static readonly SolidColorBrush ContrastLowBrush = CreateFrozen(0xF8, 0x71, 0x71);

    private static SolidColorBrush CreateFrozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public ColorPickerControl()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => { if (IsVisible) SyncFromHex(SelectedHex); };
        SizeChanged += (_, _) => { if (IsVisible) UpdateThumbPositions(); };
    }

    private static void OnSelectedHexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColorPickerControl ctrl && !ctrl._updatingUi && ctrl.IsVisible)
            ctrl.SyncFromHex(e.NewValue as string);
    }

    private void SyncFromHex(string? hex)
    {
        if (!ThemeService.IsValidHex(hex)) return;
        _updatingUi = true;
        try
        {
            Color c = ThemeService.ParseColor(hex, "#10B981");
            (_hue, _sat, _val) = ThemeService.RgbToHsv(c);
            RenderVisuals(c, hex!.Trim().ToUpperInvariant());
        }
        finally { _updatingUi = false; }
    }

    private void CommitFromHsv()
    {
        Color c = ThemeService.HsvToRgb(_hue, _sat, _val);
        string hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        _updatingUi = true;
        try
        {
            RenderVisuals(c, hex);
            SelectedHex = hex;
        }
        finally { _updatingUi = false; }
    }

    private void RenderVisuals(Color current, string hex)
    {
        Color pureHue = ThemeService.HsvToRgb(_hue, 1.0, 1.0);
        var hueBrush = new SolidColorBrush(pureHue);
        hueBrush.Freeze();
        var swatchBrush = new SolidColorBrush(current);
        swatchBrush.Freeze();
        HueBaseLayer.Background = hueBrush;
        SwatchPreview.Background = swatchBrush;
        if (!string.Equals(HexInput.Text, hex, StringComparison.OrdinalIgnoreCase))
            HexInput.Text = hex;

        double ratio = ThemeService.ComputeContrastRatio(hex, "#18181B");
        string grade = ratio >= 7.0 ? "AAA" : ratio >= 4.5 ? "AA" : ratio >= 3.0 ? "AA Large" : "Low";
        ContrastLabel.Text = $"Contrast vs dark surface: {ratio:0.0}:1 ({grade})";
        ContrastLabel.Foreground = ratio >= 4.5
            ? ContrastGoodBrush
            : ratio >= 3.0 ? ContrastMidBrush : ContrastLowBrush;

        UpdateThumbPositions();
    }

    private void UpdateThumbPositions()
    {
        double svW = SvCanvas.ActualWidth > 0 ? SvCanvas.ActualWidth : 194;
        double svH = SvCanvas.ActualHeight > 0 ? SvCanvas.ActualHeight : 144;
        Canvas.SetLeft(SvThumb, Math.Clamp(_sat * svW - 7, -5, svW - 9));
        Canvas.SetTop(SvThumb, Math.Clamp((1.0 - _val) * svH - 7, -5, svH - 9));

        double hueH = HueCanvas.ActualHeight > 0 ? HueCanvas.ActualHeight : 144;
        Canvas.SetTop(HueThumb, Math.Clamp((_hue / 360.0) * hueH - 3, 0, hueH - 6));
    }

    private void SvCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingSv = true;
        SvBorder.CaptureMouse();
        UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void SvCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingSv) UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void SvCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingSv) return;
        _draggingSv = false;
        SvBorder.ReleaseMouseCapture();
    }

    private void UpdateSvFromPoint(Point pt)
    {
        double w = Math.Max(1, SvCanvas.ActualWidth);
        double h = Math.Max(1, SvCanvas.ActualHeight);
        _sat = Math.Clamp(pt.X / w, 0, 1);
        _val = Math.Clamp(1.0 - (pt.Y / h), 0, 1);
        CommitFromHsv();
    }

    private void HueBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingHue = true;
        HueBorder.CaptureMouse();
        UpdateHueFromPoint(e.GetPosition(HueCanvas));
    }

    private void HueBar_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingHue) UpdateHueFromPoint(e.GetPosition(HueCanvas));
    }

    private void HueBar_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingHue) return;
        _draggingHue = false;
        HueBorder.ReleaseMouseCapture();
    }

    private void UpdateHueFromPoint(Point pt)
    {
        double h = Math.Max(1, HueCanvas.ActualHeight);
        _hue = Math.Clamp(pt.Y / h, 0, 1) * 359.9;
        CommitFromHsv();
    }

    private void HexInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updatingUi) return;
        string txt = HexInput.Text.Trim();
        if (!txt.StartsWith('#') && txt.Length == 6) txt = "#" + txt;
        if (ThemeService.IsValidHex(txt))
        {
            _updatingUi = true;
            try
            {
                Color c = ThemeService.ParseColor(txt, "#10B981");
                (_hue, _sat, _val) = ThemeService.RgbToHsv(c);
                RenderVisuals(c, txt.ToUpperInvariant());
                SelectedHex = txt.ToUpperInvariant();
            }
            finally { _updatingUi = false; }
        }
    }
}
