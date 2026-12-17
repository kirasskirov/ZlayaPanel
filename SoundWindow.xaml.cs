using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ZlayaPanel;

/// <summary>Панель звука: общая громкость, микшер по программам, устройство вывода.</summary>
public partial class SoundWindow : Window
{
    private const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";

    private sealed class Row
    {
        public Grid Root = null!;
        public Slider Slider = null!;
        public TextBlock Percent = null!;
    }

    private readonly StyleManager _mgr;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private readonly Dictionary<int, Row> _rows = new();
    private bool _updating;
    private bool _muted;
    private Theme? _applied;

    public SoundWindow(StyleManager mgr)
    {
        _mgr = mgr;
        InitializeComponent();

        SourceInitialized += (_, _) => Native.HideFromAltTab(new WindowInteropHelper(this).Handle);
        Deactivated += (_, _) => HidePanel();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                HidePanel();
                e.Handled = true;
            }
        };
        _timer.Tick += (_, _) => Poll();
    }

    public void Toggle(DockAnchor a)
    {
        if (IsVisible)
        {
            HidePanel();
            return;
        }
        ShowAt(a);
    }

    public void HidePanel()
    {
        if (!IsVisible) return;
        _timer.Stop();
        Hide();
    }

    private void ShowAt(DockAnchor a)
    {
        var th = _mgr.AppliedDockTheme;
        if (_applied != th)
        {
            _applied = th;
            ThemeApplier.Apply(th, Resources);
        }

        Poll();
        _timer.Start();

        // Как в Windows: правый край панели — у правого края экрана, низ — над доком.
        Opacity = 0;
        Left = a.MonLeft + a.MonW - Width + 4;
        Top = a.BarTop;
        Show();
        UpdateLayout();
        Top = a.BarTop - 10 + 16 - ActualHeight;
        Activate();

        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        ((TranslateTransform)Card.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Подтянуть текущие значения (в том числе изменённые клавишами громкости).</summary>
    private void Poll()
    {
        var state = AudioService.GetState();
        _updating = true;
        try
        {
            if (state == null)
            {
                DeviceText.Text = "Нет устройства вывода";
                MasterSlider.IsEnabled = false;
                return;
            }

            MasterSlider.IsEnabled = true;
            if (!MasterSlider.IsMouseCaptureWithin) MasterSlider.Value = state.Volume * 100;
            MasterPercent.Text = Math.Round(state.Volume * 100) + "%";
            DeviceText.Text = state.Device;

            string lower = state.Device.ToLowerInvariant();
            bool headphones = lower.Contains("науш") || lower.Contains("headphone") || lower.Contains("headset") || lower.Contains("гарнитур");
            DeviceGlyph.Text = headphones ? "\uE7F6" : "\uE767";

            _muted = state.Muted;
            MasterGlyph.Text = state.Muted ? "\uE74F" : "\uE767";
            MuteGlyph.Text = state.Muted ? "\uE74F" : "\uE767";
        }
        finally
        {
            _updating = false;
        }

        SyncSessions(AudioService.GetSessions());
    }

    private void SyncSessions(List<AudioSession> sessions)
    {
        var keys = sessions.Select(s => s.Key).ToHashSet();

        foreach (int gone in _rows.Keys.Where(k => !keys.Contains(k)).ToList())
        {
            MixerPanel.Children.Remove(_rows[gone].Root);
            _rows.Remove(gone);
        }

        foreach (var s in sessions)
        {
            if (!_rows.TryGetValue(s.Key, out var row))
            {
                row = MakeRow(s);
                _rows[s.Key] = row;
                MixerPanel.Children.Add(row.Root);
            }

            _updating = true;
            if (!row.Slider.IsMouseCaptureWithin) row.Slider.Value = s.Volume * 100;
            row.Percent.Text = Math.Round(s.Volume * 100) + "%";
            _updating = false;
        }

        MixerEmpty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Row MakeRow(AudioSession s)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });

        var glyph = new TextBlock
        {
            Text = s.IsSystem ? "\uE713" : "\uE8D6",
            FontFamily = new FontFamily(IconFont),
            FontSize = 20,
            VerticalAlignment = VerticalAlignment.Center
        };
        var image = new Image { Width = 26, Height = 26, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var iconHost = new Grid();
        iconHost.Children.Add(glyph);
        iconHost.Children.Add(image);
        grid.Children.Add(iconHost);

        if (!string.IsNullOrEmpty(s.ExePath)) LoadIcon(s.ExePath, image, glyph);

        var name = new TextBlock { Text = s.Name, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 2) };
        var slider = new Slider { Style = (Style)FindResource("MixSlider"), Minimum = 0, Maximum = 100, Value = s.Volume * 100 };
        var percent = new TextBlock { Text = Math.Round(s.Volume * 100) + "%", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        percent.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        int key = s.Key;
        slider.ValueChanged += (_, e) =>
        {
            if (_updating) return;
            AudioService.SetSessionVolume(key, (float)(e.NewValue / 100.0));
            percent.Text = Math.Round(e.NewValue) + "%";
        };

        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        middle.Children.Add(name);
        middle.Children.Add(slider);
        Grid.SetColumn(middle, 1);
        Grid.SetColumn(percent, 2);
        grid.Children.Add(middle);
        grid.Children.Add(percent);

        return new Row { Root = grid, Slider = slider, Percent = percent };
    }

    private static async void LoadIcon(string path, Image image, TextBlock glyph)
    {
        try
        {
            var src = await IconCache.GetAsync(path);
            if (src != null)
            {
                image.Source = src;
                image.Visibility = Visibility.Visible;
                glyph.Visibility = Visibility.Collapsed;
            }
        }
        catch { }
    }

    private void OnMasterChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || !IsLoaded) return;
        AudioService.SetMasterVolume((float)(e.NewValue / 100.0));
        MasterPercent.Text = Math.Round(e.NewValue) + "%";
    }

    private void OnMute(object sender, RoutedEventArgs e)
    {
        AudioService.SetMute(!_muted);
        Poll();
    }

    private void OnClose(object sender, RoutedEventArgs e) => HidePanel();
}
