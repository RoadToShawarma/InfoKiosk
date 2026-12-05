using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace InfoKiosk;

internal sealed partial class EditorWindow
{
    private bool ConfirmGraphics(string question) =>
        Confirm("Изменение изображений", question, "Подтвердить");

    private static Button GalleryButton(FrameworkElement glyph, string title, Action click, bool selected = false,
        double size = 56, bool round = false)
    {
        var button = KioskUi.Button(glyph, click, title, round);
        button.MinHeight = 0;
        button.Width = button.Height = size;
        button.Padding = new Thickness(4);
        if (selected)
        {
            button.BorderThickness = new Thickness(3);
            button.SetResourceReference(BorderBrushProperty, "Accent");
        }
        return button;
    }

    private FrameworkElement SocialEditor()
    {
        var editor = Group();
        var details = new StackPanel();
        var networks = new ReorderGallery();
        networks.Moved += (source, destination) =>
        {
            draft.Social.Move(source, destination);
            Select(destination);
        };

        editor.Children.Add(Field("Социальные сети", networks));
        editor.Children.Add(details);
        Refresh();
        return editor;

        void Select(int index)
        {
            socialIndex = index;
            Refresh();
            QueuePreview();
        }

        void Refresh()
        {
            networks.Children.Clear();
            details.Children.Clear();
            for (int i = 0; i < draft.Social.Count; i++)
            {
                int index = i;
                var network = draft.Social[i];
                var tile = GalleryButton(KioskIcons.LinkGlyph(network, 30, false, false), network.Title,
                    () => Select(index), index == socialIndex, round: true);
                tile.SetBinding(ToolTipProperty, new Binding(nameof(network.Title)) { Source = network });
                tile.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(network.Title)) { Source = network });
                var remove = KioskUi.Button(KioskIcons.ActionIcon(KioskIcons.Close, 10), () =>
                {
                    if (!Confirm("Удаление соцсети", $"Удалить соцсеть «{network.Title}»?", "Удалить"))
                        return;
                    draft.Social.RemoveAt(index);
                    int next = socialIndex > index ? socialIndex - 1 : Math.Min(socialIndex, draft.Social.Count - 1);
                    Select(Math.Max(0, next));
                }, "Удалить соцсеть", round: true);
                var removeLabel = new Binding(nameof(network.Title)) { Source = network, StringFormat = "Удалить соцсеть «{0}»" };
                // Bind a string property so that WPF applies StringFormat.
                remove.SetBinding(AutomationProperties.NameProperty, removeLabel);
                remove.SetBinding(ToolTipProperty, new Binding { Source = remove, Path = new PropertyPath(AutomationProperties.NameProperty) });
                networks.AddItem(tile, remove);
            }
            networks.Children.Add(GalleryButton(KioskIcons.AddGlyph(26), "Добавить соцсеть", () =>
            {
                draft.Social.Add(new KioskLink { Title = "Новая соцсеть" });
                Select(draft.Social.Count - 1);
            }, round: true));
            if (draft.Social.Count == 0)
                return;
            var link = draft.Social[socialIndex];
            details.Children.Add(Field("Название", Input(link, nameof(link.Title))));
            details.Children.Add(Field("Ссылка (например, example.org)", Input(link, nameof(link.Url))));
            details.Children.Add(SocialIconGallery(link, () => Select(socialIndex)));
        }

    }

    private FrameworkElement SocialIconGallery(KioskLink link, Action refresh)
    {
        var tiles = new WrapPanel();
        const double tileSize = 42;
        const double glyphSize = 22;
        foreach (var (id, name) in KioskIcons.Presets)
        {
            var glyph = KioskIcons.PresetGlyph(id, glyphSize, id == KioskIcons.Default);
            tiles.Children.Add(GalleryButton(glyph, name, () => Choose(null, id),
                link.Icon == null && (link.BuiltInIcon ?? KioskIcons.Default) == id, size: tileSize));
        }
        foreach (string icon in draft.SocialIcons)
        {
            var glyph = new Image { Width = glyphSize, Height = glyphSize, Source = KioskUi.DecodeImage(icon) };
            string title = $"Свой значок {tiles.Children.Count - KioskIcons.Presets.Length + 1}";
            var tile = new Grid();
            tile.Children.Add(GalleryButton(glyph, title, () => Choose(icon, null), link.Icon == icon, size: tileSize));
            var remove = RemoveButton($"Удалить {title.ToLowerInvariant()}", () =>
            {
                var users = draft.Social.Where(network => network.Icon == icon).ToArray();
                string message = "Удалить значок из галереи?";
                if (users.Length > 0)
                    message += $" Стандартный значок получат соцсети: {string.Join(", ", users.Select(network => network.Title))}.";
                if (!ConfirmGraphics(message))
                    return;
                foreach (var network in users)
                {
                    network.Icon = null;
                    network.BuiltInIcon = null;
                }
                draft.SocialIcons.Remove(icon);
                refresh();
            });
            remove.Width = remove.Height = 18;
            tile.Children.Add(remove);
            tiles.Children.Add(tile);
        }
        tiles.Children.Add(GalleryButton(KioskIcons.AddGlyph(glyphSize), "Добавить значок", () => Attempt(() =>
        {
            if (ChooseImage() is not { } file)
                return;
            if (!draft.SocialIcons.Contains(file.Data))
                draft.SocialIcons.Add(file.Data);
            Choose(file.Data, null);
        }), size: tileSize));
        return Field("Значок", tiles);

        void Choose(string? data, string? id)
        {
            link.Icon = data;
            link.BuiltInIcon = id == KioskIcons.Default ? null : id;
            refresh();
        }
    }

    private static Button RemoveButton(string title, Action click)
    {
        var remove = KioskUi.Button(KioskIcons.ActionIcon(KioskIcons.Close, 10), click, title, round: true);
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        remove.VerticalAlignment = VerticalAlignment.Top;
        remove.Width = remove.Height = 26;
        remove.MinWidth = remove.MinHeight = 0;
        remove.Padding = remove.Margin = new Thickness(0);
        return remove;
    }

    private FrameworkElement BackgroundModes()
    {
        var tiles = new WrapPanel();
        var sky = (Brush)FindResource("Canvas");
        var ink = (Brush)FindResource("Ink");
        var accent = (Brush)FindResource("Accent");
        var landscape = new DrawingGroup();
        using (var drawing = landscape.Open())
        {
            drawing.DrawRectangle(sky, null, new Rect(0, 0, 24, 24));
            drawing.DrawEllipse(accent, null, new Point(7, 7), 3, 3);
            drawing.DrawGeometry(ink, null, Geometry.Parse("M0,24 L0,21 9,13 13,17 18,9 24,18 24,24 Z"));
        }
        var heading = new TextBlock { Margin = new Thickness(0, 0, 0, 4) };
        var field = new StackPanel { Margin = new Thickness(0, 6, 0, 3) };
        field.Children.Add(heading);
        field.Children.Add(tiles);
        Refresh();
        return field;

        void Refresh()
        {
            heading.Text = $"Режим отображения: {draft.BackgroundMode}";
            tiles.Children.Clear();
            foreach (string mode in MenuPage.BackgroundModes)
            {
                var brush = new DrawingBrush(landscape)
                {
                    Stretch = mode switch
                    {
                        "Заполнение" => Stretch.UniformToFill,
                        "По размеру" => Stretch.Uniform,
                        _ => Stretch.Fill
                    }
                };
                if (mode == "Замостить")
                {
                    brush.TileMode = TileMode.Tile;
                    brush.Viewport = new Rect(0, 0, 0.33, 0.5);
                }
                var frame = new Border
                {
                    Width = 40, Height = 26, BorderBrush = ink, BorderThickness = new Thickness(1),
                    Child = new Border { Background = brush }
                };
                tiles.Children.Add(GalleryButton(frame, mode, () =>
                {
                    draft.BackgroundMode = mode;
                    Refresh();
                    QueuePreview();
                }, draft.BackgroundMode == mode));
            }
        }
    }
}
