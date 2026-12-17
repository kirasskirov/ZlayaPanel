using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace ZlayaPanel;

/// <summary>Карточка стиля с анимированным макетом панели из 10 иконок.</summary>
public sealed class StyleCard
{
    private static readonly string[] IconColors =
        { "#FF5A4E", "#FFD166", "#8AB4FF", "#7BE0A0", "#C9A0FF", "#FF9F5A", "#5AD0FF", "#FF7AA8", "#D8D8E0", "#9AA5FF" };

    private readonly Border _bar;
    private readonly Border _firstIcon;
    private readonly Border _tag;
    private readonly DropShadowEffect _glow = new() { ShadowDepth = 0, BlurRadius = 6, Opacity = 0.9, Color = Colors.Cyan };

    public StylePreset Preset { get; }
    public Border Root { get; }

    public StyleCard(StylePreset preset, int delayMs)
    {
        Preset = preset;
        double radius = Math.Min(13, preset.DockRadius * 0.7);

        var icons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _firstIcon = null!;
        for (int i = 0; i < IconColors.Length; i++)
        {
            var icon = new Border
            {
                Width = 11,
                Height = 11,
                CornerRadius = new CornerRadius(3.5),
                Background = new SolidColorBrush(ColorUtil.Parse(IconColors[i], Colors.White)),
                Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0)
            };
            if (i == 0) _firstIcon = icon;
            icons.Children.Add(icon);
        }

        var sweepMove = new TranslateTransform(-70, 0);
        var sweep = new Rectangle
        {
            Width = 56,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsHitTestVisible = false,
            RenderTransform = sweepMove,
            Fill = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(70, 255, 255, 255), 0.5),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 1)
            }, 0)
        };

        var content = new Grid();
        content.Children.Add(icons);
        content.Children.Add(sweep);

        _bar = new Border
        {
            Width = 170,
            Height = 26,
            Padding = new Thickness(7),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(radius),
            Child = content,
            Clip = new RectangleGeometry(new Rect(0, 0, 170, 26), radius, radius)
        };

        var bobMove = new TranslateTransform();
        var host = new Border
        {
            Child = _bar,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 10),
            RenderTransform = bobMove
        };
        if (preset.Glow) host.Effect = _glow;

        var wall = new Border
        {
            Height = 96,
            CornerRadius = new CornerRadius(12, 12, 0, 0),
            ClipToBounds = true,
            Background = new LinearGradientBrush(
                ColorUtil.Parse(preset.WallA, Colors.Black),
                ColorUtil.Parse(preset.WallB, Colors.Black), 45),
            Child = host
        };

        // Анимации: покачивание, блик, у «Неона» — пульсирующее свечение.
        var begin = TimeSpan.FromMilliseconds(delayMs);
        bobMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -3, TimeSpan.FromSeconds(1.6))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = begin,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });
        sweepMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-70, 190, TimeSpan.FromSeconds(3.2))
        {
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = begin
        });
        if (preset.Glow)
        {
            _glow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0.4, 1, TimeSpan.FromSeconds(1))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });
        }

        // Подпись и значок «Выбрано».
        var name = new TextBlock { Text = preset.Name, FontWeight = FontWeights.SemiBold, FontSize = 13 };
        var sub = new TextBlock { Text = preset.Tagline, FontSize = 11 };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var left = new StackPanel();
        left.Children.Add(name);
        left.Children.Add(sub);

        var tagText = new TextBlock { Text = "Выбрано", FontSize = 11, FontWeight = FontWeights.SemiBold };
        tagText.SetResourceReference(TextBlock.ForegroundProperty, "OnAccentBrush");
        _tag = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2, 8, 2),
            Child = tagText,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        _tag.SetResourceReference(Border.BackgroundProperty, "AccentBrush");

        var meta = new Grid { Margin = new Thickness(10, 8, 10, 8) };
        meta.ColumnDefinitions.Add(new ColumnDefinition());
        meta.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_tag, 1);
        meta.Children.Add(left);
        meta.Children.Add(_tag);

        var stack = new StackPanel();
        stack.Children.Add(wall);
        stack.Children.Add(meta);

        Root = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(2),
            Margin = new Thickness(6),
            Cursor = Cursors.Hand,
            Child = stack
        };
        Root.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        Root.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
    }

    /// <summary>Перекрасить макет под выбранный цвет и показать, выбран ли стиль.</summary>
    public void Update(Theme t, bool selected)
    {
        if (Preset.NoBackground)
        {
            _bar.Background = Brushes.Transparent;
            _bar.BorderBrush = Brushes.Transparent;
        }
        else
        {
            _bar.Background = new SolidColorBrush(ColorUtil.WithAlpha(t.Surface, Preset.DockAlpha));
            _bar.BorderBrush = new SolidColorBrush(Preset.Glow ? t.Accent : t.Line);
        }

        _firstIcon.Background = new SolidColorBrush(t.Accent);
        _glow.Color = t.Accent;
        _tag.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        Root.SetResourceReference(Border.BorderBrushProperty, selected ? "AccentBrush" : "LineBrush");
    }
}
