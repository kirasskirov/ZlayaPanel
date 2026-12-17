using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ZlayaPanel;

/// <summary>Выбор любого оттенка: квадрат, ползунок оттенка, HEX и сохранённые цвета.</summary>
public partial class ColorPicker : UserControl
{
    private const double SvW = 220;
    private const double SvH = 140;

    private double _h, _s = 1, _v = 1;
    private bool _updating;

    /// <summary>Цвет изменился; true — пользователь закончил выбор (отпустил мышь, нажал Enter).</summary>
    public event Action<Color, bool>? ColorChanged;
    public event Action<Color>? AddSavedRequested;
    public event Action? ResetRequested;

    public ColorPicker()
    {
        InitializeComponent();
        UpdateVisuals(true);
    }

    public Color Color => ColorUtil.FromHsv(_h, _s, _v);

    public void SetColor(Color c)
    {
        var (h, s, v) = ColorUtil.ToHsv(c);
        if (s > 0.001 && v > 0.001) _h = h;
        _s = s;
        _v = v;
        UpdateVisuals(true);
    }

    public void SetSaved(IEnumerable<string> hexes)
    {
        SavedPanel.Children.Clear();
        foreach (var hex in hexes)
        {
            var c = ColorUtil.Parse(hex, Colors.Transparent);
            if (c == Colors.Transparent) continue;

            var swatch = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(c),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                ToolTip = hex
            };
            swatch.MouseLeftButtonUp += (_, _) =>
            {
                SetColor(c);
                Raise(true);
            };
            SavedPanel.Children.Add(swatch);
        }

        var add = new Button
        {
            Content = "+",
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 8, 8),
            ToolTip = "Сохранить текущий цвет"
        };
        add.Click += (_, _) => AddSavedRequested?.Invoke(Color);
        SavedPanel.Children.Add(add);
    }

    /// <summary>Показать подобранную схему и контраст для выбранного цвета.</summary>
    public void ShowTheme(Theme t, Color picked)
    {
        SchemePanel.Children.Clear();
        var items = new (Color c, string name)[]
        {
            (t.Bg, "Фон"), (t.Surface, "Поверхность"), (t.Accent, "Акцент"), (t.Text, "Текст"), (t.Muted, "Вторичный текст")
        };
        foreach (var (c, name) in items)
        {
            SchemePanel.Children.Add(new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(c),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                ToolTip = name
            });
        }

        double ca = ColorUtil.Contrast(t.Accent, t.Bg);
        double ct = ColorUtil.Contrast(t.Text, t.Bg);
        bool adjusted = t.Accent != picked;
        ContrastText.Text = $"Контраст акцента {ca:0.0}:1, текста {ct:0.0}:1 — читается хорошо"
                            + (adjusted ? ". Акцент слегка подправлен" : "");
        ContrastText.Foreground = new SolidColorBrush(Color.FromRgb(0x7B, 0xE0, 0xA0));
    }

    private void UpdateVisuals(bool updateHex)
    {
        _updating = true;
        var pure = ColorUtil.FromHsv(_h, 1, 1);
        HueFill.Fill = new SolidColorBrush(pure);
        Canvas.SetLeft(SvKnob, _s * SvW - 7);
        Canvas.SetTop(SvKnob, (1 - _v) * SvH - 7);
        SvKnob.Fill = new SolidColorBrush(Color);
        Canvas.SetLeft(HueKnob, _h / 360.0 * SvW - 7);
        Canvas.SetTop(HueKnob, 0);
        HueKnob.Fill = new SolidColorBrush(pure);
        if (updateHex) HexBox.Text = ColorUtil.ToHex(Color);
        _updating = false;
    }

    private void Raise(bool commit) => ColorChanged?.Invoke(Color, commit);

    // ----- Квадрат -----

    private void OnSvDown(object sender, MouseButtonEventArgs e)
    {
        SvBox.CaptureMouse();
        UpdateFromSv(e.GetPosition(SvBox));
    }

    private void OnSvMove(object sender, MouseEventArgs e)
    {
        if (SvBox.IsMouseCaptured) UpdateFromSv(e.GetPosition(SvBox));
    }

    private void OnSvUp(object sender, MouseButtonEventArgs e)
    {
        if (!SvBox.IsMouseCaptured) return;
        SvBox.ReleaseMouseCapture();
        Raise(true);
    }

    private void UpdateFromSv(Point p)
    {
        _s = Math.Clamp(p.X / SvW, 0, 1);
        _v = 1 - Math.Clamp(p.Y / SvH, 0, 1);
        UpdateVisuals(true);
        Raise(false);
    }

    // ----- Оттенок -----

    private void OnHueDown(object sender, MouseButtonEventArgs e)
    {
        HueBox.CaptureMouse();
        UpdateFromHue(e.GetPosition(HueBox));
    }

    private void OnHueMove(object sender, MouseEventArgs e)
    {
        if (HueBox.IsMouseCaptured) UpdateFromHue(e.GetPosition(HueBox));
    }

    private void OnHueUp(object sender, MouseButtonEventArgs e)
    {
        if (!HueBox.IsMouseCaptured) return;
        HueBox.ReleaseMouseCapture();
        Raise(true);
    }

    private void UpdateFromHue(Point p)
    {
        _h = Math.Clamp(p.X / SvW, 0, 0.9999) * 360.0;
        UpdateVisuals(true);
        Raise(false);
    }

    // ----- HEX -----

    private void OnHexChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating) return;
        string t = HexBox.Text.Trim();
        if (t.Length != 7 || t[0] != '#') return;

        var c = ColorUtil.Parse(t, Colors.Transparent);
        if (c == Colors.Transparent) return;

        var (h, s, v) = ColorUtil.ToHsv(c);
        if (s > 0.001 && v > 0.001) _h = h;
        _s = s;
        _v = v;
        UpdateVisuals(false);
        Raise(false);
    }

    private void OnHexLost(object sender, RoutedEventArgs e)
    {
        UpdateVisuals(true);
        Raise(true);
    }

    private void OnHexKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        UpdateVisuals(true);
        Raise(true);
        Keyboard.ClearFocus();
    }

    private void OnReset(object sender, RoutedEventArgs e) => ResetRequested?.Invoke();
}
