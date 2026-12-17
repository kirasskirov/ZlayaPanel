using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ZlayaPanel;

/// <summary>Док на одном мониторе: «Пуск», закреплённые и открытые приложения, кнопка звука.</summary>
public partial class DockWindow : Window
{
    private const double Sigma = 70;
    private const double Gap = 10;
    private const double SectionGap = 22;
    private const double Pad = 12;
    private const double BottomMargin = 10;
    private const double SideMargin = 12;
    private const double Slack = 20;

    private enum Kind { Start, App, Sound }

    private sealed class Entry
    {
        public Kind Kind;
        public string Path = "";
        public string Title = "";
        public bool Pinned;
        public IntPtr Hwnd;
        public ImageSource? Icon;
        public bool Running => Hwnd != IntPtr.Zero;
        public Image Image = null!;
        public Ellipse Dot = null!;
        public TranslateTransform Bounce = new();
        public ScaleTransform Scl = new();
        public TransformGroup Xf = null!;
        public double Scale = 1;

        public Entry() { Xf = new TransformGroup(); Xf.Children.Add(Scl); Xf.Children.Add(Bounce); }
    }

    private readonly StyleManager _mgr;
    private MonitorRect _mon;
    private readonly List<Entry> _entries = new();
    private readonly HashSet<int> _bounds = new();
    private readonly Dictionary<string, BitmapSource?> _icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _poll;
    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(380) };
    private Entry? _hoverEntry;
    private string _signature = "";
    private double? _mouseX;
    private bool _animating = true;
    private bool _closed;
    private bool _shown;
    private bool _refreshing;
    private bool _refreshAgain;
    private double _w = 400, _h = 140, _size = 48, _maxScale = 1.6;
    private double _barLeft, _barWidth = 200;
    private bool _alignLeft;
    private Brush _accent = Brushes.White;

    public event Action? SettingsRequested;
    public event Action? ExitRequested;

    public MonitorRect Monitor => _mon;

    public DockWindow(StyleManager mgr, MonitorRect monitor)
    {
        _mgr = mgr;
        _mon = monitor;
        InitializeComponent();
        Bar.Opacity = 0;

        SourceInitialized += (_, _) => Native.MakeToolWindow(new WindowInteropHelper(this).Handle);
        MouseMove += (_, e) => { _mouseX = e.GetPosition(Surface).X; _animating = true; };
        MouseLeave += (_, _) => { _mouseX = null; _animating = true; };

        CompositionTarget.Rendering += OnRender;

        // Открытые окна опрашиваем в фоновом потоке раз в 1.2 с; док перестраивается только при изменениях.
        _poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _poll.Tick += (_, _) => Refresh(false);
        _poll.Start();

        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (_hoverEntry is Entry e && e.Running) ShowPreview(e);
        };

        Closed += (_, _) =>
        {
            _closed = true;
            _poll.Stop();
            _hoverTimer.Stop();
            CompositionTarget.Rendering -= OnRender;
        };

        Refresh(true);
    }

    public void Rebuild(MonitorRect monitor)
    {
        _mon = monitor;
        Refresh(true);
    }

    public void RefreshNow() => Refresh(true);

    // ---------- Фоновое обновление ----------

    private async void Refresh(bool force)
    {
        if (_closed) return;
        var cfg = _mgr.Applied;
        if (cfg == null) return;

        if (_refreshing)
        {
            _refreshAgain |= force;
            return;
        }

        _refreshing = true;
        try
        {
            var pinned = cfg.DockItems.ToList();
            var known = new HashSet<string>(_icons.Keys, StringComparer.OrdinalIgnoreCase);

            // Перебор окон и загрузка иконок — не в потоке интерфейса, чтобы анимации не подвисали.
            var data = await Task.Run(() =>
            {
                var running = Native.GetRunningApps();
                var loaded = new Dictionary<string, BitmapSource?>(StringComparer.OrdinalIgnoreCase);
                foreach (var path in pinned.Concat(running.Select(r => r.ExePath)))
                {
                    if (known.Contains(path) || loaded.ContainsKey(path)) continue;
                    loaded[path] = Native.LoadIconForDock(path);
                }
                return (running, loaded);
            });

            if (_closed) return;
            foreach (var kv in data.loaded) _icons[kv.Key] = kv.Value;

            string sig = string.Join("|", pinned)
                + "##" + string.Join("|", data.running.Select(r => r.ExePath + "@" + r.Hwnd))
                + "##" + cfg.StyleId + cfg.CustomAccent + cfg.PaintDock + cfg.StartButton + cfg.SoundButton
                + cfg.IconSize + cfg.Magnification + cfg.SyncStart + cfg.StartAlignLeft
                + "##" + _mon.Left + "," + _mon.Top + "," + _mon.Right + "," + _mon.Bottom;

            if (force || sig != _signature)
            {
                _signature = sig;
                Build(cfg, pinned, data.running);
            }
        }
        catch { }
        finally
        {
            _refreshing = false;
            if (_refreshAgain && !_closed)
            {
                _refreshAgain = false;
                Refresh(true);
            }
        }
    }

    private void Build(AppConfig cfg, List<string> pinned, List<RunningApp> running)
    {
        var preset = _mgr.AppliedPreset;
        var theme = _mgr.AppliedDockTheme;
        ApplyLook(preset, theme);
        _mgr.PreviewIfAny?.HideNow();

        foreach (var e in _entries)
        {
            Surface.Children.Remove(e.Image);
            Surface.Children.Remove(e.Dot);
        }
        _entries.Clear();
        _bounds.Clear();

        // Слева: «Пуск» и закреплённые. Дальше: открытые, но не закреплённые. В конце: звук.
        if (cfg.StartButton) AddSystem(Kind.Start, theme);

        foreach (var path in pinned)
        {
            var run = running.FirstOrDefault(r => Same(r.ExePath, path));
            AddEntry(path, true, run?.Hwnd ?? IntPtr.Zero, run?.Title ?? FileTitle(path));
        }
        int leftCount = _entries.Count;

        foreach (var r in running.Where(r => !pinned.Any(p => Same(p, r.ExePath))))
            AddEntry(r.ExePath, false, r.Hwnd, r.Title);
        int afterRunning = _entries.Count;

        if (cfg.SoundButton) AddSystem(Kind.Sound, theme);

        if (leftCount > 0 && _entries.Count > leftCount) _bounds.Add(leftCount - 1);
        if (afterRunning > leftCount && _entries.Count > afterRunning) _bounds.Add(afterRunning - 1);

        // Размеры в единицах WPF: пиксели монитора делим на масштаб системы.
        double sc = Native.SystemScale;
        double monLeft = _mon.Left / sc, monTop = _mon.Top / sc;
        double monW = _mon.Width / sc, monH = _mon.Height / sc;

        int n = _entries.Count;
        double size = cfg.IconSize;
        _maxScale = Math.Max(1.0, cfg.Magnification);
        double extra = _bounds.Count * (SectionGap - Gap);

        // Если иконок слишком много для экрана — уменьшаем их, чтобы всё поместилось.
        double need = n * size * _maxScale + Math.Max(0, n - 1) * Gap + extra + 2 * Pad;
        double avail = monW - 120;
        if (need > avail && need > 0) size = Math.Max(24, Math.Floor(size * avail / need));
        _size = size;

        // Размер иконки фиксирован; рост при наведении — это только ScaleTransform (плавно, без перерасчёта растра).
        foreach (var en in _entries)
        {
            en.Image.Width = size;
            en.Image.Height = size;
            en.Scl.CenterX = size / 2;
            en.Scl.CenterY = size;
        }

        double maxTotal = n * size * _maxScale + Math.Max(0, n - 1) * Gap + extra;
        _w = Math.Min(monW, Math.Max(240, maxTotal + 2 * Pad + 2 * Slack));
        _h = size * _maxScale + Pad + BottomMargin + 14;
        _alignLeft = cfg.SyncStart && cfg.StartAlignLeft;

        Width = _w;
        Height = _h;
        Left = _alignLeft ? monLeft + SideMargin - Slack : monLeft + (monW - _w) / 2;
        Top = monTop + monH - _h;

        foreach (var e in _entries) e.Scale = 1;
        _animating = true;
        OnRender(null, EventArgs.Empty);

        if (!_shown)
        {
            _shown = true;
            Bar.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)));
        }
    }

    private void ApplyLook(StylePreset p, Theme t)
    {
        Bar.Background = p.NoBackground
            ? new SolidColorBrush(Color.FromArgb(1, 0, 0, 0))
            : new SolidColorBrush(ColorUtil.WithAlpha(t.Surface, p.DockAlpha));
        Bar.BorderBrush = p.NoBackground ? Brushes.Transparent : new SolidColorBrush(p.Glow ? t.Accent : t.Line);
        Bar.BorderThickness = new Thickness(p.NoBackground ? 0 : 1);
        Bar.CornerRadius = new CornerRadius(p.DockRadius);
        Bar.Effect = p.NoBackground
            ? null
            : new DropShadowEffect
            {
                BlurRadius = p.Glow ? 24 : 28,
                ShadowDepth = 0,
                Opacity = p.Glow ? 0.8 : 0.5,
                Color = p.Glow ? t.Accent : (t.Light ? Color.FromRgb(0x30, 0x30, 0x40) : Colors.Black)
            };
        _accent = new SolidColorBrush(t.Accent);
    }

    // ---------- Элементы дока ----------

    private Image MakeImage(ImageSource? source, Entry entry)
    {
        var img = new Image
        {
            Source = source,
            Cursor = Cursors.Hand,
            ToolTip = entry.Title,
            RenderTransform = entry.Xf
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }

    private void AddSystem(Kind kind, Theme theme)
    {
        var entry = new Entry { Kind = kind, Title = kind == Kind.Start ? "Пуск" : "Звук" };
        var img = MakeImage(kind == Kind.Start ? MakeStartIcon(theme.Text) : MakeSoundIcon(theme.Text), entry);

        if (kind == Kind.Start)
        {
            img.MouseLeftButtonUp += (_, _) =>
            {
                Bounce(entry);
                _mgr.ToggleStart(GetAnchor());
            };
        }
        else
        {
            img.MouseLeftButtonUp += (_, _) =>
            {
                Bounce(entry);
                _mgr.ToggleSound(GetAnchor(CenterOf(entry)));
            };
            // Колесо мыши над значком звука меняет общую громкость.
            img.MouseWheel += (_, e) => AudioService.ChangeMasterVolume(e.Delta > 0 ? 0.02f : -0.02f);
        }

        entry.Image = img;
        entry.Dot = new Ellipse { Width = 5, Height = 5, Fill = _accent, Visibility = Visibility.Collapsed };
        Surface.Children.Add(img);
        Surface.Children.Add(entry.Dot);
        _entries.Add(entry);
    }

    private void AddEntry(string path, bool pinned, IntPtr hwnd, string title)
    {
        _icons.TryGetValue(path, out var src);
        if (src == null) return;

        var entry = new Entry { Kind = Kind.App, Path = path, Title = title, Pinned = pinned, Hwnd = hwnd, Icon = src };
        var img = MakeImage(src, entry);
        img.MouseLeftButtonUp += (_, _) => OnClick(entry);
        img.MouseEnter += (_, _) => BeginHover(entry);
        img.MouseLeave += (_, _) => EndHover(entry);
        img.ContextMenu = BuildMenu(entry);

        entry.Image = img;
        entry.Dot = new Ellipse
        {
            Width = 5,
            Height = 5,
            Fill = _accent,
            Visibility = entry.Running ? Visibility.Visible : Visibility.Collapsed
        };

        Surface.Children.Add(img);
        Surface.Children.Add(entry.Dot);
        _entries.Add(entry);
    }

    private static ImageSource MakeStartIcon(Color color)
    {
        var brush = new SolidColorBrush(color);
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
        double[] xs = { 16, 52 };
        foreach (double y in xs)
            foreach (double x in xs)
                group.Children.Add(new GeometryDrawing(brush, null, new RectangleGeometry(new Rect(x, y, 32, 32), 4, 4)));
        return new DrawingImage(group);
    }

    private static ImageSource MakeSoundIcon(Color color)
    {
        var brush = new SolidColorBrush(color);
        var pen = new Pen(brush, 6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
        group.Children.Add(new GeometryDrawing(brush, null, Geometry.Parse("M14,38 L30,38 L50,20 L50,80 L30,62 L14,62 Z")));
        group.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse("M61,38 Q73,50 61,62")));
        group.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse("M69,26 Q91,50 69,74")));
        return new DrawingImage(group);
    }

    private ContextMenu BuildMenu(Entry e)
    {
        var menu = new ContextMenu();

        var pin = new MenuItem { Header = e.Pinned ? "Открепить из дока" : "Закрепить в доке" };
        pin.Click += (_, _) =>
        {
            if (e.Pinned) _mgr.UnpinItem(e.Path);
            else _mgr.PinItem(e.Path);
            Refresh(true);
        };
        menu.Items.Add(pin);

        if (e.Running)
        {
            var close = new MenuItem { Header = "Закрыть окно" };
            close.Click += (_, _) => Native.CloseWindow(e.Hwnd);
            menu.Items.Add(close);
        }
        return menu;
    }

    // ---------- Наведение и клики ----------

    private void BeginHover(Entry e)
    {
        var cfg = _mgr.Applied;
        if (cfg == null || !cfg.HoverPreview || !e.Running) return;
        _hoverEntry = e;
        _mgr.PreviewIfAny?.CancelHide();
        _hoverTimer.Stop();
        _hoverTimer.Start();
    }

    private void EndHover(Entry e)
    {
        if (_hoverEntry == e) _hoverEntry = null;
        _hoverTimer.Stop();
        _mgr.PreviewIfAny?.ScheduleHide();
    }

    private void ShowPreview(Entry e)
    {
        if (_closed) return;
        _mgr.Preview.ShowFor(e.Hwnd, e.Title, e.Icon, GetAnchor(CenterOf(e)), _mgr.AppliedDockTheme);
    }

    private static double CenterOf(Entry e) => Canvas.GetLeft(e.Image) + e.Image.Width / 2;

    private void OnClick(Entry e)
    {
        _hoverTimer.Stop();
        _mgr.PreviewIfAny?.HideNow();

        if (e.Running) Native.Activate(e.Hwnd);
        else Launch(e.Path);
        Bounce(e);
    }

    private static void Launch(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось запустить:\n" + path + "\n\n" + ex.Message, "Злая панель");
        }
    }

    private void Bounce(Entry e)
    {
        var anim = new DoubleAnimation(0, -_size * 0.35, TimeSpan.FromMilliseconds(220))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(2),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        e.Bounce.BeginAnimation(TranslateTransform.YProperty, anim);
    }

    /// <summary>Где сейчас док (в единицах WPF): от этого зависит положение «Пуска», звука и предпросмотра.</summary>
    public DockAnchor GetAnchor(double? centerLocal = null)
    {
        double sc = Native.SystemScale;
        double monLeft = _mon.Left / sc, monTop = _mon.Top / sc;
        double monW = _mon.Width / sc, monH = _mon.Height / sc;
        double barTop = Top + _h - BottomMargin - (_size + 2 * Pad);
        double barLeft = Left + _barLeft;
        double cx = Left + (centerLocal ?? (_barLeft + _barWidth / 2));
        return new DockAnchor(monLeft, monTop, monW, monH, Top, barTop, barLeft, _alignLeft, cx);
    }

    // ---------- Отрисовка ----------

    /// <summary>Каждый кадр: масштаб иконок по расстоянию до курсора, плавное движение к цели.</summary>
    private void OnRender(object? sender, EventArgs e)
    {
        if (!_animating && _mouseX == null) return;

        double size = _size;
        int n = _entries.Count;
        double barH = size + 2 * Pad;
        double barTop = _h - BottomMargin - barH;
        double baseline = _h - BottomMargin - Pad;

        if (n == 0)
        {
            _barWidth = 220;
            _barLeft = _alignLeft ? Slack : (_w - 220) / 2;
            Bar.Width = _barWidth;
            Bar.Height = barH;
            Canvas.SetLeft(Bar, _barLeft);
            Canvas.SetTop(Bar, barTop);
            _animating = false;
            return;
        }

        double extra = _bounds.Count * (SectionGap - Gap);
        double GapAfter(int i) => _bounds.Contains(i) ? SectionGap : Gap;

        // Положения иконок в покое — нужны для расстояния до курсора.
        double restTotal = n * size + Math.Max(0, n - 1) * Gap + extra;
        double rx = _alignLeft ? Slack + Pad : (_w - restTotal) / 2;
        var centers = new double[n];
        for (int i = 0; i < n; i++)
        {
            centers[i] = rx + size / 2;
            rx += size + GapAfter(i);
        }

        var sizes = new double[n];
        bool moving = false;
        for (int i = 0; i < n; i++)
        {
            double target = 1;
            if (_mouseX is double mx && _maxScale > 1)
            {
                double d = mx - centers[i];
                target = 1 + (_maxScale - 1) * Math.Exp(-(d * d) / (2 * Sigma * Sigma));
            }

            var en = _entries[i];
            en.Scale += (target - en.Scale) * 0.28;
            if (Math.Abs(target - en.Scale) < 0.002) en.Scale = target;
            else moving = true;

            sizes[i] = size * en.Scale;
        }

        double total = sizes.Sum() + Math.Max(0, n - 1) * Gap + extra;
        double x = _alignLeft ? Slack + Pad : (_w - total) / 2;
        _barLeft = x - Pad;
        _barWidth = total + 2 * Pad;

        for (int i = 0; i < n; i++)
        {
            var en = _entries[i];
            double s = sizes[i];

            double k = s / size;
            en.Scl.ScaleX = k;
            en.Scl.ScaleY = k;
            Canvas.SetLeft(en.Image, x + s / 2 - size / 2);
            Canvas.SetTop(en.Image, baseline - size);

            Canvas.SetLeft(en.Dot, x + s / 2 - 2.5);
            Canvas.SetTop(en.Dot, _h - BottomMargin - 7);

            x += s + GapAfter(i);
        }

        Bar.Width = _barWidth;
        Bar.Height = barH;
        Canvas.SetLeft(Bar, _barLeft);
        Canvas.SetTop(Bar, barTop);

        if (!moving) _animating = false;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        foreach (var f in files) _mgr.PinItem(f);
        Refresh(true);
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string FileTitle(string path) => System.IO.Path.GetFileNameWithoutExtension(path);

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void OnExit(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
}
