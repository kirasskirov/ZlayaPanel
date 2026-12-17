using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ZlayaPanel;

/// <summary>
/// Живой предпросмотр окна программы при наведении на её иконку в доке (миниатюра DWM:
/// показывает то, что сейчас происходит в окне).
/// </summary>
public sealed class PreviewWindow : Window
{
    private readonly Border _holder = new() { CornerRadius = new CornerRadius(8), ClipToBounds = true };
    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12), Visibility = Visibility.Collapsed };
    private readonly Image _icon = new() { Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) };
    private readonly DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromMilliseconds(280) };
    private IntPtr _thumb = IntPtr.Zero;
    private IntPtr _src = IntPtr.Zero;
    private bool _toolStyled;
    private Theme? _applied;

    public PreviewWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        SizeToContent = SizeToContent.Manual;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 12;

        _holder.SetResourceReference(Border.BackgroundProperty, "BgBrush");
        _note.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        _holder.Child = _note;

        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        header.Children.Add(_icon);
        header.Children.Add(_title);

        var root = new StackPanel { Margin = new Thickness(12) };
        root.Children.Add(header);
        root.Children.Add(_holder);

        var frame = new Border { BorderThickness = new Thickness(1), Child = root };
        frame.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        Content = frame;

        SetResourceReference(ForegroundProperty, "TextBrush");
        SetResourceReference(BackgroundProperty, "PanelBrush");

        _hideTimer.Tick += (_, _) => HideNow();
        MouseEnter += (_, _) => _hideTimer.Stop();
        MouseLeave += (_, _) => ScheduleHide();
        MouseLeftButtonUp += (_, _) =>
        {
            Native.Activate(_src);
            HideNow();
        };
        Closed += (_, _) => Unregister();
    }

    public void ShowFor(IntPtr src, string title, ImageSource? icon, DockAnchor a, Theme theme)
    {
        _hideTimer.Stop();
        if (_applied != theme)
        {
            _applied = theme;
            ThemeApplier.Apply(theme, Resources);
        }

        _src = src;
        _title.Text = title;
        _icon.Source = icon;
        _icon.Visibility = icon == null ? Visibility.Collapsed : Visibility.Visible;

        IntPtr hwnd = new WindowInteropHelper(this).EnsureHandle();
        if (!_toolStyled)
        {
            Native.MakeToolWindow(hwnd);
            Native.RoundCorners(hwnd);
            _toolStyled = true;
        }

        Unregister();
        double sc = Native.SystemScale;
        _thumb = Native.ThumbRegister(hwnd, src, out int sw, out int sh);

        double tw, th;
        if (_thumb != IntPtr.Zero && sw > 0 && sh > 0)
        {
            double scale = Math.Min(1.0, Math.Min(300.0 * sc / sw, 190.0 * sc / sh));
            tw = Math.Max(120, sw * scale / sc);
            th = Math.Max(70, sh * scale / sc);
            _note.Visibility = Visibility.Collapsed;
        }
        else
        {
            Unregister();
            tw = 280;
            th = 110;
            _note.Text = "Предпросмотр недоступен: окно свёрнуто или закрыто для просмотра";
            _note.Visibility = Visibility.Visible;
        }

        _holder.Width = tw;
        _holder.Height = th;
        _title.MaxWidth = Math.Max(100, tw - 30);

        double width = Math.Max(tw, 220) + 24 + 2;
        double height = th + 12 + 26 + 8 + 12 + 2;
        Width = width;
        Height = height;

        double left = a.CenterX - width / 2;
        left = Math.Max(a.MonLeft + 8, Math.Min(left, a.MonLeft + a.MonW - width - 8));
        Left = left;
        Top = a.WindowTop - 6 - height;

        if (!IsVisible) Show();
        UpdateLayout();

        if (_thumb != IntPtr.Zero)
        {
            var p = _holder.TransformToAncestor(this).Transform(new Point(0, 0));
            int l = (int)Math.Round(p.X * sc);
            int t = (int)Math.Round(p.Y * sc);
            int r = (int)Math.Round((p.X + tw) * sc);
            int b = (int)Math.Round((p.Y + th) * sc);
            Native.ThumbUpdate(_thumb, l, t, r, b);
        }
    }

    public void ScheduleHide()
    {
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    public void CancelHide() => _hideTimer.Stop();

    public void HideNow()
    {
        _hideTimer.Stop();
        Unregister();
        if (IsVisible) Hide();
    }

    private void Unregister()
    {
        if (_thumb != IntPtr.Zero)
        {
            Native.ThumbUnregister(_thumb);
            _thumb = IntPtr.Zero;
        }
    }
}
