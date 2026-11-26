using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace InfoKiosk;

internal sealed class MenuView : Grid
{
    private const double LinkHeight = 80;
    private const double Gap = 20;
    private const double NavigationHeight = 60;
    private static readonly Lazy<ImageSource> DefaultBackground = new(() => KioskUi.VisitorImage("Assets/MenuBackground.jpg"));

    private readonly KioskSettings settings;
    private readonly Action<KioskLink>? open;
    private readonly Action? addElements;
    private readonly int? previewPage;
    private readonly Border background = new() { IsHitTestVisible = false };
    private readonly Grid body = new() { Margin = new Thickness(24, 100, 24, 100) };
    private readonly StackPanel links = new()
    {
        MaxWidth = 600,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    private int pageIndex;
    private int batchIndex;
    private int pageSize = 1;
    private int socialBatch;

    public MenuView(KioskSettings settings, Action<KioskLink>? open, Action? about, int? previewPage = null,
        Action? addElements = null)
    {
        this.settings = settings;
        this.open = open;
        this.previewPage = previewPage;
        this.addElements = addElements;
        pageIndex = previewPage ?? 0;

        SetResourceReference(BackgroundProperty, "Canvas");
        ClipToBounds = true;
        Children.Add(background);
        body.Children.Add(links);
        body.SizeChanged += (_, _) => FillLinks();
        Children.Add(body);

        var info = RoundButton(new Image { Source = KioskUi.VisitorImage("AboutGlyph.png"), Width = 9, Height = 41 },
            () => about?.Invoke(), "О программе");
        info.HorizontalAlignment = HorizontalAlignment.Right;
        info.VerticalAlignment = VerticalAlignment.Top;
        info.Margin = new Thickness(0, 40, 40, 0);
        Children.Add(info);

        if (settings.ShowMap || settings.ShowSocial && settings.Social.Count > 0)
            Children.Add(DrawExtras());

        DrawPage();
    }

    private MenuPage Page => settings.Pages[pageIndex];
    private int BatchCount => Math.Max(1, (Page.Links.Count + pageSize - 1) / pageSize);

    private void DrawPage()
    {
        background.Background = Page.ShowBackground
            ? new ImageBrush(KioskUi.DecodeImage(Page.BackgroundImage) ?? DefaultBackground.Value)
                { Stretch = Stretch.UniformToFill }
            : null;
        FillLinks();
    }

    private void FillLinks()
    {
        if (body.ActualWidth <= 0 || body.ActualHeight <= 0)
            return;

        bool hasOtherPages = previewPage == null && settings.Pages.Count > 1;
        double height = body.ActualHeight;
        int capacity = Capacity(height);
        bool needsNavigation = hasOtherPages || Page.Links.Count > capacity;
        pageSize = needsNavigation ? Capacity(height - NavigationHeight - Gap) : capacity;
        batchIndex = Math.Min(batchIndex, BatchCount - 1);
        double linkHeight = Math.Min(LinkHeight, Math.Max(30, height - (needsNavigation ? NavigationHeight + Gap : 0)));
        links.Width = Math.Min(links.MaxWidth, body.ActualWidth);
        links.Children.Clear();

        int end = Math.Min(Page.Links.Count, (batchIndex + 1) * pageSize);
        for (int i = batchIndex * pageSize; i < end; i++)
        {
            var button = LinkButton(Page.Links[i], linkHeight);
            if (i > batchIndex * pageSize)
                button.Margin = new Thickness(0, Gap, 0, 0);
            links.Children.Add(button);
        }

        if (Page.Links.Count == 0)
        {
            var empty = KioskUi.VisitorButton(addElements != null ? "+  Добавить элементы" : "На этой странице пока нет ссылок",
                () => addElements?.Invoke(), addElements != null ? "Добавить элементы" : null);
            empty.Height = linkHeight;
            empty.FontSize = 22;
            empty.IsHitTestVisible = empty.Focusable = addElements != null;
            KioskUi.MenuShadow(empty);
            links.Children.Add(empty);
        }

        bool hasPrevious = batchIndex > 0 || hasOtherPages && pageIndex > 0;
        bool hasNext = batchIndex + 1 < BatchCount || hasOtherPages && pageIndex + 1 < settings.Pages.Count;
        if (hasPrevious || hasNext)
        {
            var navigation = new Grid { Margin = new Thickness(0, Gap, 0, 0), Height = NavigationHeight };
            if (hasPrevious)
                navigation.Children.Add(NavigationButton(-1));
            if (hasNext)
                navigation.Children.Add(NavigationButton(1));
            links.Children.Add(navigation);
        }
    }

    private static int Capacity(double height) => Math.Max(1, Math.Min(7, (int)((height + Gap) / (LinkHeight + Gap))));

    private Button LinkButton(KioskLink link, double height)
    {
        double iconSize = Math.Max(20, height - 10);
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(iconSize) });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(iconSize) });

        var icon = new Grid { Width = iconSize, Height = iconSize, VerticalAlignment = VerticalAlignment.Center };
        icon.Children.Add(new Ellipse { Fill = KioskUi.VisitorBlue });
        var picture = KioskUi.DecodeImage(link.Icon);
        if (picture != null)
        {
            icon.Children.Add(new Ellipse { Fill = new ImageBrush(picture) { Stretch = Stretch.Uniform } });
        }
        else
        {
            icon.Children.Add(new TextBlock
            {
                Text = "↗", FontSize = iconSize / 2.1, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            });
        }
        content.Children.Add(icon);

        var label = new TextBlock
        {
            Text = link.Title, FontSize = Math.Min(Page.FontSize, height / 1.55), Foreground = KioskUi.VisitorInk,
            FontWeight = Page.FontStyle.Contains("Полужирный") ? FontWeights.SemiBold : FontWeights.Normal,
            FontStyle = Page.FontStyle.IndexOf("курсив", StringComparison.OrdinalIgnoreCase) >= 0 ? FontStyles.Italic : FontStyles.Normal,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            MaxHeight = height - 10, Margin = new Thickness(5, 0, 5, 0)
        };
        SetColumn(label, 1);
        content.Children.Add(label);

        var button = KioskUi.VisitorButton(content, () => open?.Invoke(link), link.Title);
        button.Height = height;
        button.Padding = new Thickness(5);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        KioskUi.MenuShadow(button);
        return button;
    }

    private Button NavigationButton(int direction)
    {
        bool back = direction < 0;
        string title = back ? "Назад" : "Далее";
        var face = new DockPanel { LastChildFill = true };
        var arrow = new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(25), Width = 50, Height = 50,
            Child = new Path
            {
                Data = Geometry.Parse(back ? "M 14,0 L 0,11 L 14,22" : "M 0,0 L 14,11 L 0,22"),
                Stroke = KioskUi.VisitorBlue, StrokeThickness = 5,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        DockPanel.SetDock(arrow, back ? Dock.Left : Dock.Right);
        face.Children.Add(arrow);
        face.Children.Add(new TextBlock
        {
            Text = title, Foreground = Brushes.White, FontSize = 22, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        });

        var button = KioskUi.VisitorButton(face, () => Move(direction), title);
        button.Width = Math.Min(200, Math.Max(0, (links.Width - 8) / 2));
        button.Background = KioskUi.VisitorBlue;
        button.HorizontalAlignment = back ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Padding = new Thickness(5);
        KioskUi.MenuShadow(button);
        return button;
    }

    private Grid DrawExtras()
    {
        var space = new Grid { Height = 60, Margin = new Thickness(40, 0, 40, 44), VerticalAlignment = VerticalAlignment.Bottom };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        space.Children.Add(buttons);
        if (settings.ShowMap)
        {
            var map = new KioskLink { Title = settings.MapService, Url = settings.MapUrl };
            var mapButton = RoundButton(new TextBlock { Text = "⌖", FontSize = 34, Foreground = KioskUi.VisitorInk },
                () => open?.Invoke(map), "Организация на карте · " + map.Title);
            mapButton.Margin = new Thickness(0, 0, 20, 0);
            buttons.Children.Add(mapButton);
        }

        var socials = new StackPanel { Orientation = Orientation.Horizontal };
        if (settings.ShowSocial && settings.Social.Count > 0)
        {
            buttons.Children.Add(socials);
            space.SizeChanged += (_, _) => FillSocials(space.ActualWidth, socials);
        }
        return space;
    }

    private void FillSocials(double width, StackPanel socials)
    {
        int slots = Math.Max(1, (int)((width + 20) / 80) - (settings.ShowMap ? 1 : 0));
        bool hasBatches = settings.Social.Count > slots;
        int visible = hasBatches ? Math.Max(1, slots - 2) : slots;
        int batches = (settings.Social.Count + visible - 1) / visible;
        socialBatch = Math.Min(socialBatch, batches - 1);
        socials.Children.Clear();

        if (hasBatches)
            AddSocialNavigation(-1, "BrowserBack", "Предыдущие соцсети", socialBatch > 0);
        int end = Math.Min(settings.Social.Count, (socialBatch + 1) * visible);
        for (int i = socialBatch * visible; i < end; i++)
        {
            var link = settings.Social[i];
            var picture = KioskUi.DecodeImage(link.Icon);
            object face = picture == null
                ? new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(link.Title) ? "↗" : StringInfo.GetNextTextElement(link.Title.Trim()).ToUpperInvariant(),
                    FontSize = 24, Foreground = KioskUi.VisitorInk
                }
                : new Image { Source = picture, Width = 37, Height = 37 };
            var button = RoundButton(face, () => open?.Invoke(link), link.Title);
            button.Margin = new Thickness(0, 0, 20, 0);
            socials.Children.Add(button);
        }
        if (hasBatches)
            AddSocialNavigation(1, "BrowserForward", "Следующие соцсети", socialBatch + 1 < batches);

        void AddSocialNavigation(int direction, string icon, string title, bool enabled)
        {
            var button = RoundButton(KioskUi.VisitorIcon(icon, 14, 22), () =>
            {
                socialBatch += direction;
                FillSocials(width, socials);
            }, title);
            button.Margin = new Thickness(0, 0, 20, 0);
            button.IsEnabled = enabled;
            socials.Children.Add(button);
        }
    }

    private static Button RoundButton(object face, Action clicked, string title)
    {
        var button = KioskUi.VisitorButton(face, clicked, title);
        button.Width = button.Height = 60;
        KioskUi.MenuShadow(button);
        return button;
    }

    private void Move(int direction)
    {
        int target = batchIndex + direction;
        if (target >= 0 && target < BatchCount)
        {
            batchIndex = target;
            FillLinks();
            return;
        }
        if (previewPage != null || pageIndex + direction < 0 || pageIndex + direction >= settings.Pages.Count)
            return;

        pageIndex += direction;
        batchIndex = direction > 0 ? 0 : int.MaxValue;
        DrawPage();
    }
}
