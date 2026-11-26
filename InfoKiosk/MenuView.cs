using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace InfoKiosk;

internal sealed class MenuView : Grid
{
    private readonly KioskSettings settings;
    private readonly Action<KioskLink>? open;
    private readonly Action? about;
    private readonly int? previewPage;
    private int pageIndex;
    private int batchIndex;
    private int pageSize = 1;
    private int socialBatch;
    private readonly Grid body = new() { Margin = new Thickness(0, 12, 0, 12) };
    private readonly TextBlock position = KioskUi.Text("", 15, "Muted");
    private readonly Button previous;
    private readonly Button next;

    public MenuView(KioskSettings settings, Action<KioskLink>? open, Action? about, int? previewPage = null)
    {
        this.settings = settings;
        this.open = open;
        this.about = about;
        this.previewPage = previewPage;
        pageIndex = previewPage ?? 0;

        previous = KioskUi.Button("‹", () => Move(-1), "Предыдущая страница", true);
        next = KioskUi.Button("›", () => Move(1), "Следующая страница", true);
        body.SizeChanged += (_, _) => FillTiles();
        DrawPage();
    }

    private int BatchCount => Math.Max(1, (settings.Pages[pageIndex].Links.Count + pageSize - 1) / pageSize);

    private void DrawPage()
    {
        if (previous.Parent is StackPanel oldPagination)
            oldPagination.Children.Clear();
        Children.Clear();
        RowDefinitions.Clear();
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var page = settings.Pages[pageIndex];
        var background = page.ShowBackground ? KioskUi.DecodeImage(page.BackgroundImage) : null;
        SetResourceReference(BackgroundProperty, "Canvas");
        if (background != null)
        {
            var image = new Image { Source = background, Stretch = Stretch.UniformToFill, Opacity = 0.72, IsHitTestVisible = false };
            var bounds = new Border { Child = image, ClipToBounds = true };
            SetRowSpan(bounds, 3);
            Children.Add(bounds);
        }

        var heading = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        heading.Children.Add(KioskUi.Text("Инфокиоск библиотеки", 15, "Muted"));
        var title = KioskUi.Text(page.Title, 34);
        title.FontWeight = FontWeights.SemiBold;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.Children.Add(title);
        var header = new DockPanel { LastChildFill = true };
        var info = KioskUi.Button("О программе", () => about?.Invoke());
        DockPanel.SetDock(info, Dock.Right);
        header.Children.Add(info);
        header.Children.Add(heading);
        Children.Add(KioskUi.Panel(header, new Thickness(24, 10, 24, 10)));

        body.Margin = new Thickness(22, 12, 22, 12);
        SetRow(body, 1);
        Children.Add(body);

        var pagination = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        position.Margin = new Thickness(12, 0, 12, 0);
        pagination.Children.Add(previous);
        pagination.Children.Add(position);
        pagination.Children.Add(next);
        var footerContent = new StackPanel();
        footerContent.Children.Add(pagination);
        if (settings.ShowMap || settings.ShowSocial && settings.Social.Count > 0)
            footerContent.Children.Add(DrawExtras());
        var footerPanel = KioskUi.Panel(footerContent, new Thickness(22, 4, 22, 4));
        SetRow(footerPanel, 2);
        Children.Add(footerPanel);

        FillTiles();
    }

    private DockPanel DrawExtras()
    {
        var footer = new DockPanel();
        if (settings.ShowMap)
        {
            var map = KioskUi.Button("⌖", () => open?.Invoke(new KioskLink { Title = settings.MapService, Url = settings.MapUrl }),
                "Организация на карте · " + settings.MapService, true);
            DockPanel.SetDock(map, Dock.Right);
            footer.Children.Add(map);
        }
        if (!settings.ShowSocial || settings.Social.Count == 0)
        {
            footer.LastChildFill = false;
            return footer;
        }

        var space = new Grid { MinHeight = 60 };
        var socials = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        space.Children.Add(socials);
        footer.Children.Add(space);

        void Fill()
        {
            int slots = Math.Max(1, (int)(space.ActualWidth / 60));
            bool hasPages = settings.Social.Count > slots;
            int visible = hasPages ? Math.Max(1, slots - 2) : slots;
            int batches = (settings.Social.Count + visible - 1) / visible;
            socialBatch = Math.Min(socialBatch, batches - 1);
            socials.Children.Clear();

            if (hasPages)
            {
                var back = KioskUi.Button("‹", () => { socialBatch--; Fill(); }, "Предыдущие соцсети", true);
                back.IsEnabled = socialBatch > 0;
                socials.Children.Add(back);
            }

            int end = Math.Min(settings.Social.Count, (socialBatch + 1) * visible);
            for (int i = socialBatch * visible; i < end; i++)
            {
                var link = settings.Social[i];
                var image = KioskUi.DecodeImage(link.Icon);
                object face = image == null
                    ? (string.IsNullOrWhiteSpace(link.Title) ? "↗" : StringInfo.GetNextTextElement(link.Title.Trim()).ToUpperInvariant())
                    : new Image { Source = image, Width = 29, Height = 29 };
                socials.Children.Add(KioskUi.Button(face, () => open?.Invoke(link), link.Title, true));
            }

            if (hasPages)
            {
                var forward = KioskUi.Button("›", () => { socialBatch++; Fill(); }, "Следующие соцсети", true);
                forward.IsEnabled = socialBatch + 1 < batches;
                socials.Children.Add(forward);
            }
        }

        space.SizeChanged += (_, _) => Fill();
        return footer;
    }

    private void FillTiles()
    {
        if (body.ActualWidth <= 0 || body.ActualHeight <= 0)
            return;
        var page = settings.Pages[pageIndex];
        int columns = Math.Max(1, Math.Min(3, (int)(body.ActualWidth / 228)));
        int rows = Math.Max(1, Math.Min(3, (int)(body.ActualHeight / 110)));
        pageSize = rows * columns;
        batchIndex = Math.Min(batchIndex, BatchCount - 1);
        body.Children.Clear();

        var tiles = new UniformGrid { Columns = columns, Rows = rows };
        body.Children.Add(tiles);
        int end = Math.Min(page.Links.Count, (batchIndex + 1) * pageSize);
        for (int i = batchIndex * pageSize; i < end; i++)
        {
            var link = page.Links[i];
            var label = KioskUi.Text(link.Title, page.FontSize);
            label.FontWeight = page.FontStyle.Contains("Полужирный") ? FontWeights.SemiBold : FontWeights.Normal;
            label.FontStyle = page.FontStyle.IndexOf("курсив", StringComparison.OrdinalIgnoreCase) >= 0 ? FontStyles.Italic : FontStyles.Normal;
            label.TextWrapping = TextWrapping.Wrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.MaxHeight = page.FontSize * 2.45;

            var tile = new DockPanel { LastChildFill = true };
            var image = KioskUi.DecodeImage(link.Icon);
            FrameworkElement icon = image == null ? KioskUi.Text("↗", 24, "Accent") :
                new Image { Source = image, Width = 36, Height = 36 };
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 12, 0);
            tile.Children.Add(icon);
            tile.Children.Add(label);
            var button = KioskUi.Button(tile, () => open?.Invoke(link), link.Title);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Margin = new Thickness(6);
            tiles.Children.Add(button);
        }

        if (page.Links.Count == 0)
        {
            var empty = KioskUi.Text("На этой странице пока нет ссылок", 20, "Muted");
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            body.Children.Add(empty);
        }

        bool canChangePage = previewPage == null && settings.Pages.Count > 1;
        previous.IsEnabled = batchIndex > 0 || canChangePage && pageIndex > 0;
        next.IsEnabled = batchIndex + 1 < BatchCount || canChangePage && pageIndex + 1 < settings.Pages.Count;
        position.Text = previewPage == null ? $"{pageIndex + 1} / {settings.Pages.Count}" : page.Title;
        if (BatchCount > 1)
            position.Text += $"   ·   {batchIndex + 1} / {BatchCount}";
        var visibility = canChangePage || BatchCount > 1 ? Visibility.Visible : Visibility.Hidden;
        previous.Visibility = visibility;
        next.Visibility = visibility;
        position.Visibility = visibility;
    }

    private void Move(int direction)
    {
        int target = batchIndex + direction;
        if (target >= 0 && target < BatchCount)
        {
            batchIndex = target;
            FillTiles();
            return;
        }
        if (previewPage != null || pageIndex + direction < 0 || pageIndex + direction >= settings.Pages.Count)
            return;
        pageIndex += direction;
        batchIndex = direction > 0 ? 0 : BatchCount - 1;
        DrawPage();
    }
}
