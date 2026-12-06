using System;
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
    private const double RoundButtonSize = 60;
    private const double SocialGap = 20d / 1.5;
    private static readonly Lazy<ImageSource> DefaultBackground = new(() => KioskUi.VisitorImage("Assets/MenuBackground.jpg"));

    private readonly KioskSettings settings;
    private readonly Action<KioskLink>? open;
    private readonly Action? addElements;
    private int initialLink;
    private int initialSocial;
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

    public MenuView(KioskSettings settings, Action<KioskLink>? open, Action? about, int initialPage = 0,
        Action? addElements = null, Action? exit = null, Action? openMap = null, Action? openSettings = null,
        int initialLink = 0, int initialSocial = 0)
    {
        this.settings = settings;
        this.open = open;
        this.initialLink = initialLink;
        this.initialSocial = initialSocial;
        this.addElements = addElements;
        pageIndex = initialPage;

        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SetResourceReference(BackgroundProperty, "Canvas");
        ClipToBounds = true;
        Children.Add(background);
        body.Children.Add(links);
        body.SizeChanged += (_, _) => FillLinks();
        Children.Add(body);

        var info = RoundButton(KioskIcons.VisitorGlyph("AboutGlyph.png", 9, 41, settings.UsesVisitorAccent, Night),
            () => about?.Invoke(), "О программе");
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top
        };
        if (openSettings != null && addElements != null)
        {
            AddAction(KioskIcons.Cross(26, plus: true, fill: Night ? Brushes.White : null), addElements, "Редактор");
            AddAction(KioskIcons.ActionIcon(KioskIcons.Gear, 30), openSettings, "Параметры");
        }
        actions.Children.Add(info);

        void AddAction(FrameworkElement icon, Action action, string title)
        {
            var button = RoundButton(icon, action, title);
            button.Margin = new Thickness(0, 0, 12, 0);
            actions.Children.Add(button);
        }
        if (exit != null)
        {
            var close = RoundButton(KioskIcons.Cross(26, fill: Night ? Brushes.White : null), exit, "Закрыть");
            close.Margin = new Thickness(12, 0, 0, 0);
            actions.Children.Add(close);
        }
        var header = new DockPanel
        {
            Margin = new Thickness(40, 40, 40, 0), VerticalAlignment = VerticalAlignment.Top,
            LastChildFill = false
        };
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        if (settings.ShowLogo && KioskUi.DecodeImage(settings.LogoImage) is { } image)
        {
            double scale = (105 + settings.LogoScale) / 100;
            body.Margin = new Thickness(24, 40 + RoundButtonSize * scale, 24, 100);
            var logo = new Border
            {
                MaxWidth = 200 * scale, Height = RoundButtonSize * scale, CornerRadius = new CornerRadius(16 * scale),
                HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false,
                Child = new Image { Source = image, Stretch = Stretch.Uniform }
            };
            if (settings.ShowLogoBackground)
            {
                logo.Background = Night ? NightSurface : Brushes.White;
                logo.Padding = new Thickness(12 * scale, 6 * scale, 12 * scale, 6 * scale);
                KioskUi.MenuShadow(logo);
            }
            header.Children.Add(logo);
        }
        Children.Add(header);

        if (settings.ShowMap || settings.ShowSocial && settings.Social.Count > 0)
            Children.Add(DrawExtras(openMap));

        DrawPage();
    }

    private bool Night => settings.Theme == "Ночная";
    private Brush NightSurface => (Brush)FindResource("Panel");

    private VisitorButton MenuButton(object face, Action action, string? title = null)
    {
        var button = KioskUi.VisitorButton(face, action, title);
        if (Night)
        {
            button.Background = NightSurface;
            button.Foreground = Brushes.White;
        }
        return button;
    }

    private MenuPage Page => settings.Pages[Math.Min(pageIndex, settings.Pages.Count - 1)];
    private int BatchCount => Math.Max(1, (Page.Links.Count + pageSize - 1) / pageSize);

    private void DrawPage()
    {
        background.Background = null;
        if (settings.ShowBackground)
        {
            var image = settings.BackgroundIndex == 0 ? DefaultBackground.Value :
                KioskUi.DecodeImage(settings.Backgrounds[settings.BackgroundIndex - 1]) ?? DefaultBackground.Value;
            var brush = new ImageBrush(image) { Stretch = settings.BackgroundMode switch
            {
                "По размеру" => Stretch.Uniform,
                "Растянуть" => Stretch.Fill,
                "Замостить" => Stretch.Fill,
                _ => Stretch.UniformToFill
            } };
            if (settings.BackgroundMode == "Замостить")
            {
                brush.TileMode = TileMode.Tile;
                brush.ViewportUnits = BrushMappingMode.Absolute;
                brush.Viewport = new Rect(0, 0, image.Width, image.Height);
            }
            background.Background = brush;
        }
        FillLinks();
    }

    private void FillLinks()
    {
        if (body.ActualWidth <= 0 || body.ActualHeight <= 0)
            return;

        bool hasOtherPages = settings.Pages.Count > 1;
        double height = body.ActualHeight;
        int capacity = Capacity(height);
        bool needsNavigation = hasOtherPages || Page.Links.Count > capacity;
        pageSize = needsNavigation ? Capacity(height - NavigationHeight - Gap) : capacity;
        if (initialLink > 0)
        {
            batchIndex = initialLink / pageSize;
            initialLink = 0;
        }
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

        if (Page.Links.Count == 0 && addElements != null)
        {
            var badge = CreateLinkBadge(linkHeight);
            badge.Children.Add(KioskIcons.Cross(badge.Width * 0.38, plus: true, fill: Night ? NightSurface : Brushes.White));
            links.Children.Add(LinkFaceButton(badge, new TextBlock
            {
                Text = "Добавить элементы", FontSize = Math.Min(22, linkHeight / 1.55),
                FontFamily = MenuPage.FontFamilies[MenuPage.DefaultFontFamily]
            }, addElements, linkHeight));
        }
        else if (Page.Links.Count == 0)
        {
            var empty = MenuButton("На этой странице пока нет ссылок", () => { });
            empty.Height = linkHeight;
            empty.CornerRadius = new CornerRadius(linkHeight / 2);
            empty.FontSize = 22;
            empty.FontFamily = MenuPage.FontFamilies[MenuPage.DefaultFontFamily];
            empty.IsHitTestVisible = empty.Focusable = false;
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
        var icon = CreateLinkBadge(height);
        FrameworkElement glyph;
        var picture = KioskUi.DecodeImage(link.Icon);
        if (picture != null)
            glyph = new Image { Source = picture, Stretch = Stretch.Uniform };
        else if (Night)
        {
            var source = KioskUi.VisitorImage($"Assets/{link.BuiltInIcon ?? KioskIcons.Default}.png");
            glyph = KioskIcons.MaskedGlyph(source, icon.Width * 0.64, icon.Height * 0.64, NightSurface);
        }
        else
            glyph = KioskIcons.PageLinkGlyph(link.BuiltInIcon ?? KioskIcons.Default, icon.Width * 0.64,
                settings.UsesVisitorAccent);

        glyph.RenderTransformOrigin = new Point(0.5, 0.5);
        glyph.RenderTransform = new ScaleTransform(link.IconScale / 100, link.IconScale / 100);
        icon.Clip = new EllipseGeometry(new Rect(0, 0, icon.Width, icon.Height));
        icon.Children.Add(glyph);

        var label = new TextBlock
        {
            FontFamily = MenuPage.FontFamilies[Page.FontFamily], Text = link.Title, FontSize = Math.Min(Page.FontSize, height / 1.55),
            TextDecorations = Page.Underline ? TextDecorations.Underline : null,
            FontWeight = Page.FontStyle.Contains("Полужирный") ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = Page.FontStyle.IndexOf("курсив", StringComparison.OrdinalIgnoreCase) >= 0 ? FontStyles.Italic : FontStyles.Normal
        };
        return LinkFaceButton(icon, label, () => open?.Invoke(link), height, MenuPage.FontColors[Page.FontColor]);
    }

    private Grid CreateLinkBadge(double height)
    {
        double size = Math.Max(20, height - 10);
        var icon = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        var circle = new Ellipse();
        if (Night)
            circle.Fill = Brushes.White;
        else
            circle.SetResourceReference(Shape.FillProperty, "Accent");
        icon.Children.Add(circle);
        return icon;
    }

    private Button LinkFaceButton(Grid icon, TextBlock label, Action clicked, double height, Brush? textColor = null)
    {
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(icon.Width) });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(icon.Width) });
        content.Children.Add(icon);
        label.Foreground = textColor ?? KioskUi.MenuTextBrush(settings.Theme);
        label.TextAlignment = TextAlignment.Center;
        label.TextWrapping = TextWrapping.Wrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.MaxHeight = height - 10;
        label.Margin = new Thickness(5, 0, 5, 0);
        SetColumn(label, 1);
        content.Children.Add(label);

        var button = MenuButton(content, clicked, label.Text);
        button.Height = height;
        button.CornerRadius = new CornerRadius(height / 2);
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
        var chevron = KioskUi.NavigationArrow(back, settings.UsesVisitorAccent);
        chevron.RenderTransform = new TranslateTransform(back ? -2 : 2, 0);
        if (Night)
            chevron.Stroke = NightSurface;
        var arrow = new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(25), Width = 50, Height = 50,
            Child = chevron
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
        button.CornerRadius = new CornerRadius(Math.Min(NavigationHeight, button.Width) / 2);
        button.Background = Night ? NightSurface : KioskUi.VisitorBlue;
        if (settings.UsesVisitorAccent)
            button.SetResourceReference(Control.BackgroundProperty, "Accent");
        button.HorizontalAlignment = back ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Padding = new Thickness(5);
        KioskUi.MenuShadow(button);
        return button;
    }

    private Grid DrawExtras(Action? openMap)
    {
        var space = new Grid { Height = RoundButtonSize, Margin = new Thickness(40, 0, 40, 44), VerticalAlignment = VerticalAlignment.Bottom };
        space.ColumnDefinitions.Add(new ColumnDefinition());
        space.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bool showSocials = settings.ShowSocial && settings.Social.Count > 0;
        if (settings.ShowMap)
        {
            var mapButton = RoundButton(KioskIcons.VisitorGlyph("Assets/Map.png", RoundButtonSize, RoundButtonSize, settings.UsesVisitorAccent, Night),
                () => openMap?.Invoke(), "Организация на карте · " + settings.MapService);
            mapButton.Margin = new Thickness(showSocials ? Gap : 0, 0, 0, 0);
            SetColumn(mapButton, 1);
            space.Children.Add(mapButton);
        }

        if (showSocials)
        {
            var socials = new StackPanel { Orientation = Orientation.Horizontal };
            var socialRow = new Viewbox
            {
                Child = socials, StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var socialSpace = new Grid();
            socialSpace.Children.Add(socialRow);
            space.Children.Add(socialSpace);
            socialSpace.SizeChanged += (_, _) => FillSocials(socialSpace.ActualWidth, socials);
        }
        return space;
    }

    private void FillSocials(double width, StackPanel socials)
    {
        int slots = Math.Max(1, (int)((width + SocialGap) / (RoundButtonSize + SocialGap)));
        bool hasBatches = settings.Social.Count > slots;
        int visible = hasBatches ? Math.Max(1, slots - 2) : slots;
        int batches = (settings.Social.Count + visible - 1) / visible;
        if (initialSocial > 0 && width > 0)
        {
            socialBatch = initialSocial / visible;
            initialSocial = 0;
        }
        socialBatch = Math.Min(socialBatch, batches - 1);
        socials.Children.Clear();

        if (hasBatches)
            AddSocialNavigation(-1, "BrowserBack", "Предыдущие соцсети", socialBatch > 0);
        int end = Math.Min(settings.Social.Count, (socialBatch + 1) * visible);
        for (int i = socialBatch * visible; i < end; i++)
        {
            var link = settings.Social[i];
            var button = RoundButton(KioskIcons.LinkGlyph(link, 37, settings.UsesVisitorAccent, Night), () => open?.Invoke(link), link.Title);
            AddSocialButton(button);
        }
        if (hasBatches)
            AddSocialNavigation(1, "BrowserForward", "Следующие соцсети", socialBatch + 1 < batches);

        void AddSocialNavigation(int direction, string icon, string title, bool enabled)
        {
            var glyph = KioskIcons.MaskedGlyph((ImageSource)FindResource(icon), 14, 22,
                Night ? Brushes.White : (Brush)FindResource("Accent"));
            var button = RoundButton(glyph, () =>
            {
                socialBatch += direction;
                FillSocials(width, socials);
            }, title);
            button.IsEnabled = enabled;
            AddSocialButton(button);
        }

        void AddSocialButton(Button button)
        {
            if (socials.Children.Count > 0)
                button.Margin = new Thickness(SocialGap, 0, 0, 0);
            socials.Children.Add(button);
        }
    }

    private Button RoundButton(object face, Action clicked, string title)
    {
        var button = MenuButton(face, clicked, title);
        if (settings.UsesVisitorAccent)
            button.SetResourceReference(Control.ForegroundProperty, "Accent");
        button.Width = button.Height = RoundButtonSize;
        button.CornerRadius = new CornerRadius(RoundButtonSize / 2);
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
        if (pageIndex + direction < 0 || pageIndex + direction >= settings.Pages.Count)
            return;

        pageIndex += direction;
        batchIndex = direction > 0 ? 0 : int.MaxValue;
        DrawPage();
    }
}
