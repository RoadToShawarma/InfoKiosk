using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Microsoft.Win32;

namespace InfoKiosk;

internal sealed class EditorWindow : AdministrationWindow
{
    private readonly TabControl tabs = new();

    public EditorWindow(Window owner, KioskSettings current) : base(owner, current, "Редактор")
    {
        Layout.Children.Add(tabs);
        var menu = Group();
        var pages = List(draft.Pages, 96);
        var pageDetails = Group();
        pages.SelectionChanged += (_, _) =>
        {
            pageDetails.Children.Clear();
            if (pages.SelectedItem is not MenuPage page)
                return;
            pageDetails.Children.Add(Field("Название страницы", Input(page, nameof(page.Title))));
            pageDetails.Children.Add(Row(
                Field("Начертание кнопок", Choice(page, nameof(page.FontStyle), MenuPage.FontStyles)),
                Field("Размер шрифта", Choice(page, nameof(page.FontSize),
                    new double[] { 14, 16, 18, 20, 22, 24, 26, 28, 30, 32, 36, 40, 42 }))));
            pageDetails.Children.Add(Check("Показывать фоновое изображение", page, nameof(page.ShowBackground)));
            pageDetails.Children.Add(ImageEditor("Фон", () => page.BackgroundImage, data => page.BackgroundImage = data));
            pageDetails.Children.Add(LinkEditor(page.Links, false));
        };
        menu.Children.Add(Field("Страницы меню", pages));
        menu.Children.Add(Row(
            KioskUi.Button("Добавить страницу", () =>
            {
                var page = new MenuPage { Title = $"Страница {draft.Pages.Count + 1}" };
                draft.Pages.Add(page);
                pages.SelectedItem = page;
            }),
            KioskUi.Button("Удалить страницу", () =>
            {
                if (draft.Pages.Count > 1)
                    RemoveSelected(draft.Pages, pages);
            }),
            KioskUi.Button("↑", () => MoveSelected(draft.Pages, pages, -1), "Переместить страницу вверх"),
            KioskUi.Button("↓", () => MoveSelected(draft.Pages, pages, 1), "Переместить страницу вниз"),
            KioskUi.Button("Предпросмотр", () => Preview(pages.SelectedIndex))));
        menu.Children.Add(pageDetails);
        pages.SelectedIndex = 0;
        AddTab("Меню и ссылки", menu);

        var extras = Group();
        extras.Children.Add(Check("Показывать блок соцсетей", draft, nameof(draft.ShowSocial)));
        extras.Children.Add(LinkEditor(draft.Social, true));
        extras.Children.Add(Check("Показывать кнопку карты", draft, nameof(draft.ShowMap)));
        extras.Children.Add(Field("Сервис карт", Choice(draft, nameof(draft.MapService), KioskSettings.MapServices)));
        extras.Children.Add(Field("Ссылка на организацию (без протокола добавится https://)", Input(draft, nameof(draft.MapUrl))));
        AddTab("Соцсети и карта", extras);
        tabs.SelectedIndex = 0;
    }

    private void AddTab(string title, UIElement content) =>
        tabs.Items.Add(new TabItem
        {
            Header = title,
            Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        });

    private StackPanel LinkEditor(ObservableCollection<KioskLink> links, bool social)
    {
        var editor = Group();
        var list = List(links, 96);
        var fields = Group();
        list.SelectionChanged += (_, _) =>
        {
            fields.Children.Clear();
            if (list.SelectedItem is not KioskLink link)
                return;
            fields.Children.Add(Field("Название", Input(link, nameof(link.Title))));
            fields.Children.Add(Field("Ссылка (например, example.org)", Input(link, nameof(link.Url))));
            fields.Children.Add(social
                ? SocialIconEditor(link)
                : ImageEditor("Иконка", () => link.Icon, data => link.Icon = data));
        };
        editor.Children.Add(Field(social ? "Социальные сети" : "Кнопки страницы", list));
        editor.Children.Add(Row(
            KioskUi.Button(social ? "Добавить соцсеть" : "Добавить ссылку", () =>
            {
                var link = new KioskLink { Title = social ? "Новая соцсеть" : "Новая ссылка" };
                links.Add(link);
                list.SelectedItem = link;
                status.Text = "";
            }),
            KioskUi.Button("Удалить", () => RemoveSelected(links, list)),
            KioskUi.Button("↑", () => MoveSelected(links, list, -1), "Переместить вверх"),
            KioskUi.Button("↓", () => MoveSelected(links, list, 1), "Переместить вниз")));
        editor.Children.Add(fields);
        if (links.Count > 0)
            list.SelectedIndex = 0;
        return editor;
    }

    private FrameworkElement SocialIconEditor(KioskLink link)
    {
        var picker = new ComboBox { MinHeight = 32 };
        ComboBoxItem? customItem = null;
        foreach (var (id, name) in KioskIcons.Presets)
        {
            var item = IconOption(name, KioskIcons.PresetGlyph(id, 16), id);
            picker.Items.Add(item);
            if (id == (link.BuiltInIcon ?? KioskIcons.Default))
                picker.SelectedItem = item;
        }
        if (KioskUi.DecodeImage(link.Icon) is { } custom)
            SelectCustom(custom);

        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is ComboBoxItem { Tag: string id })
            {
                link.BuiltInIcon = id == KioskIcons.Default ? null : id;
                link.Icon = null;
                if (customItem != null)
                {
                    picker.Items.Remove(customItem);
                    customItem = null;
                }
            }
        };

        var upload = KioskUi.Button("Загрузить свой значок", () => Attempt(() =>
        {
            if (ChooseImage() is not { } file)
                return;
            link.Icon = file.Data;
            link.BuiltInIcon = null;
            SelectCustom(file.Image);
        }));
        return Field("Значок", Row(picker, upload));

        void SelectCustom(System.Windows.Media.ImageSource source)
        {
            if (customItem != null)
                picker.Items.Remove(customItem);
            customItem = IconOption("Свой значок", new Image { Source = source, Width = 16, Height = 16 });
            picker.Items.Add(customItem);
            picker.SelectedItem = customItem;
        }
    }

    private static ComboBoxItem IconOption(string name, FrameworkElement glyph, string? id = null)
    {
        var badge = new Border
        {
            CornerRadius = new CornerRadius(12), Width = 24, Height = 24,
            Margin = new Thickness(0, 0, 8, 0), Child = glyph
        };
        if (id == KioskIcons.Default)
            badge.SetResourceReference(Border.BackgroundProperty, "Accent");
        var row = Row(badge, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
        return new ComboBoxItem { Content = row, Tag = id };
    }

    private FrameworkElement ImageEditor(string label, Func<string?> read, Action<string?> write)
    {
        var image = new Image { Width = 56, Height = 44, Source = KioskUi.DecodeImage(read()) };
        return Field(label, Row(image, KioskUi.Button("Выбрать файл", () => Attempt(() =>
        {
            if (ChooseImage() is { } file)
            {
                write(file.Data);
                image.Source = file.Image;
            }
        })), KioskUi.Button("Убрать", () =>
        {
            write(null);
            image.Source = null;
        })));
    }

    private (string Data, System.Windows.Media.ImageSource Image)? ChooseImage()
    {
        var dialog = new OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico" };
        if (dialog.ShowDialog(this) != true)
            return null;
        if (new FileInfo(dialog.FileName).Length > 12 * 1024 * 1024)
            throw new InvalidDataException("Выберите изображение размером до 12 МБ.");
        var data = Convert.ToBase64String(File.ReadAllBytes(dialog.FileName));
        var image = KioskUi.DecodeImage(data) ?? throw new InvalidDataException("Не удалось открыть изображение.");
        return (data, image);
    }

    private void Preview(int pageIndex)
    {
        if (pageIndex < 0)
            return;
        var preview = new Window
        {
            Owner = this,
            Title = "Предпросмотр меню",
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = Math.Min(Owner.ActualWidth, 920),
            Height = Math.Min(Owner.ActualHeight, 680),
            Icon = Icon
        };
        var canvas = new MenuView(draft, null, null, pageIndex)
        {
            Width = Owner.ActualWidth,
            Height = Owner.ActualHeight
        };
        preview.Content = new Viewbox { Child = canvas, Stretch = System.Windows.Media.Stretch.Uniform };
        preview.ShowDialog();
    }

    private static void RemoveSelected<T>(ObservableCollection<T> items, ListBox list)
    {
        int index = list.SelectedIndex;
        if (index < 0)
            return;
        items.RemoveAt(index);
        list.SelectedIndex = Math.Min(index, items.Count - 1);
    }

    private static void MoveSelected<T>(ObservableCollection<T> items, ListBox list, int direction)
    {
        int index = list.SelectedIndex;
        int target = index + direction;
        if (index < 0 || target < 0 || target >= items.Count)
            return;
        items.Move(index, target);
        list.SelectedIndex = target;
    }

}
