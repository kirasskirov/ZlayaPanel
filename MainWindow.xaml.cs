using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ZlayaPanel;

public partial class MainWindow : Window
{
    private static readonly string[] Categories = { "Все", "Тёмные", "Цветные", "Светлые" };

    private readonly StyleManager _m;
    private readonly List<StyleCard> _cards = new();
    private readonly List<Button> _chips = new();
    private string _category = "Все";
    private bool _ready;
    private readonly DispatcherTimer _sizeTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };

    private AppConfig Cfg => _m.Config;
    private StylePreset Preset => StylePreset.ById(Cfg.StyleId);

    public MainWindow(StyleManager manager)
    {
        InitializeComponent();
        _m = manager;
        Height = Math.Min(800, SystemParameters.WorkArea.Height - 40);

        // Размер иконок меняется на лету, но не чаще, чем раз в 120 мс.
        _sizeTimer.Tick += (_, _) =>
        {
            _sizeTimer.Stop();
            _m.SetDockSizes((int)SizeSlider.Value, Math.Round(MagSlider.Value, 1));
        };

        BuildChips();
        BuildCards();
        LoadControls();

        Picker.ColorChanged += OnPickerChanged;
        Picker.AddSavedRequested += OnAddSaved;
        Picker.ResetRequested += OnPickerReset;
        _m.DockItemsChanged += () => Dispatcher.Invoke(() => RefreshDockItems());

        RefreshMonitors();
        RefreshDockItems();
        RefreshVisuals();
        _ready = true;
    }

    // ---------- Построение ----------

    private void BuildChips()
    {
        foreach (var name in Categories)
        {
            var chip = new Button
            {
                Style = (Style)FindResource("Chip"),
                Content = name,
                Margin = new Thickness(0, 0, 8, 0)
            };
            string category = name;
            chip.Click += (_, _) =>
            {
                _category = category;
                ApplyFilter();
            };
            _chips.Add(chip);
            ChipsPanel.Children.Add(chip);
        }
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        foreach (var card in _cards)
        {
            card.Root.Visibility = _category == "Все" || card.Preset.Category == _category
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        for (int i = 0; i < _chips.Count; i++)
            Mark(_chips[i], Categories[i] == _category);
    }

    private void BuildCards()
    {
        int i = 0;
        foreach (var preset in StylePreset.All)
        {
            var card = new StyleCard(preset, i++ * 250);
            string id = preset.Id;
            card.Root.MouseLeftButtonUp += (_, _) => SelectStyle(id);
            _cards.Add(card);
            StyleGrid.Children.Add(card.Root);
        }
    }

    private void LoadControls()
    {
        DockBox.IsChecked = Cfg.DockEnabled;
        AutostartBox.IsChecked = Autostart.IsEnabled;
        HidePanelBox.IsChecked = Cfg.HideSystemPanel;
        SyncBox.IsChecked = Cfg.SyncStart;
        StartBtnBox.IsChecked = Cfg.StartButton;
        PaintPanelBox.IsChecked = Cfg.PaintPanel;
        PaintDockBox.IsChecked = Cfg.PaintDock;
        PaintUiBox.IsChecked = Cfg.PaintUi;

        Picker.SetColor(ThemeService.Accent(Cfg, Preset, true));
        Picker.SetSaved(Cfg.SavedColors);
        UpdateSeg();

        WinKeyBox.IsChecked = Cfg.WinKeyStart;
        SoundBtnBox.IsChecked = Cfg.SoundButton;
        HoverBox.IsChecked = Cfg.HoverPreview;

        SizeSlider.Value = Cfg.IconSize;
        MagSlider.Value = Cfg.Magnification;
        SizeText.Text = Cfg.IconSize + " px";
        MagText.Text = "×" + Cfg.Magnification.ToString("0.0");
    }

    private static void Mark(Button b, bool on)
    {
        b.SetResourceReference(Control.BackgroundProperty, on ? "AccentBrush" : "CardBrush");
        b.SetResourceReference(Control.ForegroundProperty, on ? "OnAccentBrush" : "TextBrush");
    }

    private void UpdateSeg()
    {
        Mark(SegCenter, !Cfg.StartAlignLeft);
        Mark(SegLeft, Cfg.StartAlignLeft);
    }

    // ---------- Обновление внешнего вида ----------

    /// <summary>Цвета интерфейса, карточек и подбор схемы — на лету, без изменения системы.</summary>
    private void RefreshVisuals()
    {
        ThemeApplier.Apply(ThemeService.UiTheme(Cfg));

        foreach (var card in _cards)
            card.Update(ThemeService.DockTheme(Cfg, card.Preset), card.Preset.Id == Cfg.StyleId);

        Picker.ShowTheme(ThemeBuilder.Build(Picker.Color, Preset.Light), Picker.Color);
    }

    private void SelectStyle(string id)
    {
        Cfg.StyleId = id;
        if (string.IsNullOrEmpty(Cfg.CustomAccent))
            Picker.SetColor(ThemeService.Accent(Cfg, Preset, true));
        Cfg.Save();
        RefreshVisuals();
    }

    // ---------- Палитра ----------

    private void OnPickerChanged(Color color, bool commit)
    {
        Cfg.CustomAccent = ColorUtil.ToHex(color);
        RefreshVisuals();
        if (commit) Cfg.Save();
    }

    private void OnPickerReset()
    {
        Cfg.CustomAccent = null;
        Picker.SetColor(ThemeService.Accent(Cfg, Preset, true));
        Cfg.Save();
        RefreshVisuals();
    }

    private void OnAddSaved(Color color)
    {
        string hex = ColorUtil.ToHex(color);
        if (!Cfg.SavedColors.Contains(hex, StringComparer.OrdinalIgnoreCase))
        {
            Cfg.SavedColors.Add(hex);
            while (Cfg.SavedColors.Count > 10) Cfg.SavedColors.RemoveAt(0);
            Cfg.Save();
        }
        Picker.SetSaved(Cfg.SavedColors);
    }

    // ---------- Мониторы и док ----------

    private void RefreshMonitors()
    {
        MonitorsPanel.Children.Clear();
        var monitors = Native.GetMonitors();
        for (int i = 0; i < monitors.Count; i++)
        {
            int index = i;

            var label = new StackPanel();
            label.Children.Add(new TextBlock { Text = "Монитор " + (i + 1), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center });
            var kind = new TextBlock
            {
                Text = monitors[i].IsPrimary ? "основной" : "дополнительный",
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            kind.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            label.Children.Add(kind);

            var tile = new CheckBox
            {
                Style = (Style)FindResource("MonitorTile"),
                IsChecked = !Cfg.DisabledMonitors.Contains(index),
                Content = label
            };
            tile.Click += (_, _) =>
            {
                if (tile.IsChecked == true) Cfg.DisabledMonitors.Remove(index);
                else if (!Cfg.DisabledMonitors.Contains(index)) Cfg.DisabledMonitors.Add(index);
                Cfg.Save();
            };
            MonitorsPanel.Children.Add(tile);
        }
    }

    private void RefreshDockItems()
    {
        DockItemsPanel.Children.Clear();
        foreach (var path in Cfg.DockItems.ToList())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Native.LoadIcon(path);
            if (icon != null)
                row.Children.Add(new Image { Source = icon, Width = 24, Height = 24, Margin = new Thickness(0, 0, 8, 0) });
            row.Children.Add(new TextBlock
            {
                Text = System.IO.Path.GetFileNameWithoutExtension(path),
                VerticalAlignment = VerticalAlignment.Center
            });

            var remove = new Button
            {
                Content = "×",
                Padding = new Thickness(7, 0, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "Убрать из дока"
            };
            string p = path;
            remove.Click += (_, _) => _m.UnpinItem(p);
            row.Children.Add(remove);

            var chip = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 6, 6, 6),
                Margin = new Thickness(0, 0, 8, 8),
                BorderThickness = new Thickness(1),
                Child = row
            };
            chip.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            chip.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            DockItemsPanel.Children.Add(chip);
        }
        RefreshSlots();
    }

    private void RefreshSlots()
    {
        int n = Cfg.DockItems.Count + (Cfg.StartButton ? 1 : 0);
        SlotsPanel.Children.Clear();
        for (int i = 0; i < 10; i++)
        {
            var slot = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 6, 0) };
            slot.SetResourceReference(Border.BackgroundProperty, i < n ? "AccentBrush" : "LineBrush");
            SlotsPanel.Children.Add(slot);
        }
        SlotsText.Text = n <= 10
            ? $"Занято {n} из 10 слотов на каждом экране"
            : $"Закреплено {n}: иконки уменьшатся, чтобы всё поместилось";
    }

    // ---------- События ----------

    private void OnNav(object sender, RoutedEventArgs e)
    {
        switch ((string)((Button)sender).Tag)
        {
            case "styles": ScrollTo(MainScroll, StylesSection); break;
            case "colors": ScrollTo(MainScroll, ColorSection); break;
            case "dock": ScrollTo(MainScroll, DockSection); break;
            case "monitors": ScrollTo(PanelScroll, MonitorsSection); break;
            case "settings": ScrollTo(PanelScroll, SettingsSection); break;
        }
    }

    private static void ScrollTo(ScrollViewer viewer, FrameworkElement target)
    {
        var p = target.TransformToAncestor(viewer).Transform(new Point(0, 0));
        viewer.ScrollToVerticalOffset(viewer.VerticalOffset + p.Y);
    }

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        Cfg.DockEnabled = DockBox.IsChecked == true;
        Cfg.HideSystemPanel = HidePanelBox.IsChecked == true;
        Cfg.SyncStart = SyncBox.IsChecked == true;
        Cfg.StartButton = StartBtnBox.IsChecked == true;
        Cfg.PaintPanel = PaintPanelBox.IsChecked == true;
        Cfg.PaintDock = PaintDockBox.IsChecked == true;
        Cfg.PaintUi = PaintUiBox.IsChecked == true;
        Cfg.WinKeyStart = WinKeyBox.IsChecked == true;
        Cfg.SoundButton = SoundBtnBox.IsChecked == true;
        Cfg.HoverPreview = HoverBox.IsChecked == true;
        Cfg.Save();

        RefreshVisuals();
        RefreshSlots();
    }

    private void OnAutostart(object sender, RoutedEventArgs e)
    {
        try
        {
            Autostart.Set(AutostartBox.IsChecked == true);
        }
        catch (Exception ex)
        {
            AutostartBox.IsChecked = Autostart.IsEnabled;
            MessageBox.Show("Не удалось изменить автозапуск:\n" + ex.Message, "Злая панель");
        }
    }

    private void OnAlign(object sender, RoutedEventArgs e)
    {
        Cfg.StartAlignLeft = (string)((Button)sender).Tag == "left";
        Cfg.Save();
        UpdateSeg();
    }

    private void OnAddApp(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Добавить в док",
            Filter = "Программы и ярлыки|*.exe;*.lnk|Все файлы|*.*",
            Multiselect = true
        };
        if (dialog.ShowDialog(this) == true)
        {
            foreach (var file in dialog.FileNames) _m.PinItem(file);
        }
    }

    private async void OnApply(object sender, RoutedEventArgs e)
    {
        Cfg.Save();
        _m.ApplyCurrent();

        ApplyButton.Content = "Применено";
        await Task.Delay(1500);
        ApplyButton.Content = "Применить стиль";
    }

    private void OnSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        SizeText.Text = (int)e.NewValue + " px";
        _sizeTimer.Stop();
        _sizeTimer.Start();
    }

    private void OnMagChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        MagText.Text = "×" + Math.Round(e.NewValue, 1).ToString("0.0");
        _sizeTimer.Stop();
        _sizeTimer.Start();
    }

    private void OnQuit(object sender, RoutedEventArgs e) => App.Quit();

    /// <summary>Закрытие окна прячет его: док, звук и «Пуск» продолжают работать в фоне (значок в трее).</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.IsExiting)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void OnRevert(object sender, RoutedEventArgs e) => _m.Revert();
}
