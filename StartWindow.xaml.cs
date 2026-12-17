using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ZlayaPanel;

/// <summary>Собственный «Пуск»: поиск, закреплённые, рекомендуемые файлы, пользователь и питание.</summary>
public partial class StartWindow : Window
{
    private const double CardW = 620;
    private const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";

    private readonly StyleManager _mgr;
    private List<StartApp> _all = new();
    private List<StartApp> _lastResults = new();
    private bool _indexRequested;
    private Theme? _applied;

    public StartWindow(StyleManager mgr)
    {
        _mgr = mgr;
        InitializeComponent();

        string user = Environment.UserName;
        UserText.Text = user;
        AvatarText.Text = string.IsNullOrEmpty(user) ? "?" : user.Substring(0, 1).ToUpperInvariant();

        SourceInitialized += (_, _) => Native.HideFromAltTab(new WindowInteropHelper(this).Handle);
        Deactivated += (_, _) => HidePanel();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (ListSection.Visibility == Visibility.Visible && SearchBox.Text.Length == 0) ShowMain();
            else HidePanel();
            e.Handled = true;
        };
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
        if (IsVisible) Hide();
    }

    private void ShowAt(DockAnchor a)
    {
        // Цвета «Пуска» берутся из текущего стиля дока.
        var th = _mgr.AppliedDockTheme;
        if (_applied != th)
        {
            _applied = th;
            ThemeApplier.Apply(th, Resources);
        }

        double cardH = Math.Max(420, Math.Min(800, a.BarTop - a.MonTop - 24));
        double cardLeft = a.AlignLeft ? a.MonLeft + 12 : a.MonLeft + (a.MonW - CardW) / 2;
        cardLeft = Math.Max(a.MonLeft + 8, Math.Min(cardLeft, a.MonLeft + a.MonW - CardW - 8));

        Width = CardW + 32;
        Height = cardH + 32;
        Left = cardLeft - 16;
        Top = a.BarTop - 12 - cardH - 16;

        SearchBox.Text = "";
        ShowMain();
        BuildPinned();
        BuildRecent();
        EnsureIndex();

        Show();
        Activate();
        SearchBox.Focus();

        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        ((TranslateTransform)Card.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // ---------- Индекс программ и закреплённые ----------

    private void EnsureIndex()
    {
        if (_indexRequested) return;
        _indexRequested = true;
        LoadIndexAsync();
    }

    private async void LoadIndexAsync()
    {
        try
        {
            _all = await AppIndex.GetAllAsync();
            if (SeedPinned()) BuildPinned();
        }
        catch { }
    }

    /// <summary>При первом запуске закрепляем популярные программы, которые нашлись на компьютере.</summary>
    private bool SeedPinned()
    {
        if (_mgr.Config.StartPinned.Count > 0) return false;

        var builtins = Builtins.All();
        var pool = _all.Concat(builtins).ToList();
        var names = new Dictionary<string, string>
        {
            ["#store"] = "Microsoft Store",
            ["#settings"] = "Параметры",
            ["#calc"] = "Калькулятор",
            ["#notepad"] = "Блокнот",
            ["#explorer"] = "Проводник",
        };
        string[] order =
        {
            "edge", "outlook", "#store", "#settings", "paint", "xbox", "#calc", "clock|часы",
            "#notepad", "#explorer", "chrome", "telegram", "firefox", "word", "powerpoint", "excel"
        };

        var chosen = new List<string>();
        foreach (var token in order)
        {
            string? path = null;
            if (token[0] == '#')
            {
                path = builtins.FirstOrDefault(b => b.Name == names[token])?.Path;
            }
            else
            {
                foreach (var alt in token.Split('|'))
                {
                    path = pool.FirstOrDefault(a => a.Name.Contains(alt, StringComparison.OrdinalIgnoreCase))?.Path;
                    if (path != null) break;
                }
            }
            if (path != null && !chosen.Contains(path, StringComparer.OrdinalIgnoreCase)) chosen.Add(path);
        }

        foreach (var b in builtins)
            if (chosen.Count < 8 && !chosen.Contains(b.Path, StringComparer.OrdinalIgnoreCase)) chosen.Add(b.Path);

        _mgr.SetStartPinned(chosen);
        return true;
    }

    private void BuildPinned()
    {
        PinnedGrid.Children.Clear();
        foreach (var path in _mgr.Config.StartPinned.Take(16))
            PinnedGrid.Children.Add(MakeTile(path));
    }

    private FrameworkElement MakeTile(string path)
    {
        var app = AppIndex.Describe(path);

        var glyph = new TextBlock
        {
            Text = app.Glyph,
            FontFamily = new FontFamily(IconFont),
            FontSize = 30,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var image = new Image { Width = 48, Height = 48, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

        var grid = new Grid();
        grid.Children.Add(glyph);
        grid.Children.Add(image);
        LoadIconInto(path, image, glyph);

        var tile = new Border
        {
            Width = 92,
            Height = 92,
            Margin = new Thickness(6),
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Child = grid,
            ToolTip = app.Name,
            ContextMenu = BuildMenu(path, true)
        };
        tile.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        tile.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        tile.MouseEnter += (_, _) => tile.SetResourceReference(Border.BackgroundProperty, "LineBrush");
        tile.MouseLeave += (_, _) => tile.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        tile.MouseLeftButtonUp += (_, _) => Open(path);
        return tile;
    }

    private static async void LoadIconInto(string path, Image image, TextBlock glyph)
    {
        try
        {
            // Адреса вроде ms-settings: не имеют значка файла — остаётся символ.
            if (path.Contains(':') && !path.Contains('\\')) return;
            var src = await IconCache.GetAsync(path);
            if (src != null)
            {
                image.Source = src;
                glyph.Visibility = Visibility.Collapsed;
            }
        }
        catch { }
    }

    private ContextMenu BuildMenu(string path, bool pinned)
    {
        var menu = new ContextMenu();

        var open = new MenuItem { Header = "Открыть" };
        open.Click += (_, _) => Open(path);
        menu.Items.Add(open);

        var pin = new MenuItem { Header = pinned ? "Открепить от «Пуска»" : "Закрепить в «Пуске»" };
        pin.Click += (_, _) =>
        {
            if (pinned) _mgr.UnpinStart(path);
            else _mgr.PinStart(path);
            BuildPinned();
        };
        menu.Items.Add(pin);

        var dock = new MenuItem { Header = "Закрепить в доке" };
        dock.Click += (_, _) => _mgr.PinItem(path);
        menu.Items.Add(dock);

        return menu;
    }

    private void Open(string path)
    {
        HidePanel();
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось открыть:\n" + path + "\n\n" + ex.Message, "Злая панель");
        }
    }

    // ---------- Рекомендуемые файлы ----------

    private void BuildRecent()
    {
        RecentGrid.Children.Clear();
        try
        {
            var files = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent))
                .EnumerateFiles("*.lnk")
                .OrderByDescending(f => f.LastWriteTime)
                .Take(4)
                .ToList();

            foreach (var file in files)
                RecentGrid.Children.Add(MakeRecent(file.FullName));
        }
        catch { }
    }

    private FrameworkElement MakeRecent(string lnk)
    {
        string name = Path.GetFileNameWithoutExtension(lnk);

        var glyph = new TextBlock
        {
            Text = "\uE8A5",
            FontFamily = new FontFamily(IconFont),
            FontSize = 24,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var image = new Image { Width = 36, Height = 36 };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var iconHost = new Grid { Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0) };
        iconHost.Children.Add(glyph);
        iconHost.Children.Add(image);
        LoadIconInto(lnk, image, glyph);

        var title = new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold };
        var sub = new TextBlock { Text = "Недавние", FontSize = 12 };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(title);
        texts.Children.Add(sub);

        var row = new DockPanel();
        DockPanel.SetDock(iconHost, Dock.Left);
        row.Children.Add(iconHost);
        row.Children.Add(texts);

        var card = new Border
        {
            Margin = new Thickness(4),
            Padding = new Thickness(14, 12, 14, 12),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Child = row,
            ToolTip = name,
            ClipToBounds = true
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        card.MouseEnter += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "LineBrush");
        card.MouseLeave += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        card.MouseLeftButtonUp += (_, _) => Open(lnk);
        return card;
    }

    private void OnMoreRecent(object sender, RoutedEventArgs e)
    {
        HidePanel();
        try
        {
            Process.Start(new ProcessStartInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent)) { UseShellExecute = true });
        }
        catch { }
    }

    // ---------- Все приложения и поиск ----------

    private void ShowMain()
    {
        MainSection.Visibility = Visibility.Visible;
        ListSection.Visibility = Visibility.Collapsed;
    }

    private void ShowList(string title, IEnumerable<StartApp> apps, bool back)
    {
        ListTitle.Text = title;
        BackButton.Visibility = back ? Visibility.Visible : Visibility.Collapsed;
        ListPanel.Children.Clear();

        var pinned = _mgr.Config.StartPinned;
        foreach (var app in apps)
            ListPanel.Children.Add(MakeRow(app, pinned.Contains(app.Path, StringComparer.OrdinalIgnoreCase)));

        MainSection.Visibility = Visibility.Collapsed;
        ListSection.Visibility = Visibility.Visible;
    }

    private FrameworkElement MakeRow(StartApp app, bool pinned)
    {
        var glyph = new TextBlock
        {
            Text = app.Glyph,
            FontFamily = new FontFamily(IconFont),
            FontSize = 20,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var image = new Image { Width = 28, Height = 28 };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var iconHost = new Grid { Width = 36, Height = 36, Margin = new Thickness(0, 0, 12, 0) };
        iconHost.Children.Add(glyph);
        iconHost.Children.Add(image);
        LoadIconInto(app.Path, image, glyph);

        var row = new DockPanel();
        DockPanel.SetDock(iconHost, Dock.Left);
        row.Children.Add(iconHost);
        row.Children.Add(new TextBlock { Text = app.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });

        var item = new Border
        {
            Padding = new Thickness(10, 6, 10, 6),
            CornerRadius = new CornerRadius(10),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = row,
            ContextMenu = BuildMenu(app.Path, pinned)
        };
        item.MouseEnter += (_, _) => item.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        item.MouseLeave += (_, _) => item.Background = Brushes.Transparent;
        item.MouseLeftButtonUp += (_, _) => Open(app.Path);
        return item;
    }

    private void OnAllApps(object sender, RoutedEventArgs e)
    {
        EnsureIndex();
        var apps = Builtins.All().Concat(_all)
            .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase);
        ShowList("Все приложения", apps, true);
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = "";
        ShowMain();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        string q = SearchBox.Text.Trim();
        if (q.Length == 0)
        {
            if (ListTitle.Text == "Результаты поиска") ShowMain();
            return;
        }

        EnsureIndex();
        _lastResults = Builtins.All().Concat(_all)
            .Where(a => a.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(a => a.Name.StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1)
            .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(12)
            .ToList();
        ShowList("Результаты поиска", _lastResults, false);
    }

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SearchBox.Text.Trim().Length > 0 && _lastResults.Count > 0)
        {
            Open(_lastResults[0].Path);
            e.Handled = true;
        }
    }

    // ---------- Питание ----------

    private void OnPower(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = PowerButton, Placement = PlacementMode.Top };

        void Add(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        Add("Сон", () => Run("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0"));
        Add("Блокировка", () => Run("rundll32.exe", "user32.dll,LockWorkStation"));
        Add("Выход из учётной записи", () => Confirm("Выйти из учётной записи?", "shutdown.exe", "/l"));
        Add("Перезагрузка", () => Confirm("Перезагрузить компьютер?", "shutdown.exe", "/r /t 0"));
        Add("Завершение работы", () => Confirm("Выключить компьютер?", "shutdown.exe", "/s /t 0"));

        menu.IsOpen = true;
    }

    private void Confirm(string question, string file, string args)
    {
        HidePanel();
        if (MessageBox.Show(question, "Злая панель", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Run(file, args);
    }

    private void Run(string file, string args)
    {
        HidePanel();
        try
        {
            Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true });
        }
        catch { }
    }
}
