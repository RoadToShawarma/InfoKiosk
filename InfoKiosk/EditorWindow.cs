using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Microsoft.Win32;

namespace InfoKiosk;

internal sealed partial class EditorWindow : AdministrationWindow
{
    private readonly TabControl tabs = new();
    private readonly System.Windows.Threading.DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private ListBox? pageLinks;
    private int socialIndex;

    public EditorWindow(Window owner, KioskSettings current, Action<KioskSettings, int, int, int> preview)
        : base(owner, current, "Редактор")
    {
        var initialState = SettingsStore.Fingerprint(draft);
        Closing += (_, e) =>
        {
            if (DialogResult != true && !initialState.SequenceEqual(SettingsStore.Fingerprint(draft)))
                e.Cancel = !Confirm("Несохранённые изменения",
                    "Вы изменили настройки редактора. Закрыть редактор и потерять несохранённые изменения?", "Закрыть без сохранения");
        };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(this, System.Windows.Media.BitmapScalingMode.HighQuality);
        KioskUi.UseSettingsControls(this);
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/InfoKiosk;component/EditorControls.xaml", UriKind.Relative)
        });
        SetResourceReference(ForegroundProperty, "Ink");
        Layout.Children.Add(tabs);
        var menu = Group();
        var pages = List(draft.Pages, 96);
        var background = Group();
        background.Children.Add(Check("Показывать фоновое изображение", draft, nameof(draft.ShowBackground)));
        background.Children.Add(BackgroundGallery());
        background.Children.Add(BackgroundModes());
        previewTimer.Tick += (_, _) =>
        {
            previewTimer.Stop();
            if (IsVisible && pages.SelectedIndex >= 0)
                preview(draft, pages.SelectedIndex, pageLinks?.SelectedIndex ?? 0, socialIndex);
        };
        Binding.AddSourceUpdatedHandler(this, (_, _) => QueuePreview());
        Loaded += (_, _) => QueuePreview();
        Closed += (_, _) => previewTimer.Stop();
        var pageDetails = Group();
        pages.SelectionChanged += (_, _) =>
        {
            pageDetails.Children.Clear();
            pageLinks = null;
            if (pages.SelectedItem is not MenuPage page)
                return;
            pageDetails.Children.Add(Field("Название страницы", Input(page, nameof(page.Title))));
            pageDetails.Children.Add(Row(
                Field("Начертание кнопок", Choice(page, nameof(page.FontStyle), MenuPage.FontStyles)),
                Field("Размер шрифта", Choice(page, nameof(page.FontSize),
                    new double[] { 14, 16, 18, 20, 22, 24, 26, 28, 30, 32, 36, 40, 42 }))));
            pageDetails.Children.Add(LinkEditor(page.Links));
            QueuePreview();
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
                if (draft.Pages.Count > 1 && pages.SelectedItem is MenuPage selected &&
                    (!selected.Links.Any(link => link.Icon != null) || ConfirmGraphics("Удалить страницу вместе с её значками?")))
                    RemoveSelected(draft.Pages, pages);
            }),
            KioskUi.Button("↑", () => MoveSelected(draft.Pages, pages, -1), "Переместить страницу вверх"),
            KioskUi.Button("↓", () => MoveSelected(draft.Pages, pages, 1), "Переместить страницу вниз")));
        draft.Pages.CollectionChanged += (_, _) => QueuePreview();
        menu.Children.Add(pageDetails);
        pages.SelectedIndex = 0;
        AddTab("Меню и ссылки", menu);

        var social = Group();
        social.Children.Add(Check("Показывать блок соцсетей", draft, nameof(draft.ShowSocial)));
        social.Children.Add(SocialEditor());
        AddTab("Соцсети", social);

        var map = Group();
        map.Children.Add(Check("Показывать кнопку карты", draft, nameof(draft.ShowMap)));
        map.Children.Add(Field("Ссылка на организацию (без протокола добавится https://)", Input(draft, nameof(draft.MapUrl))));
        AddTab("Карта", map);

        var logo = Group();
        logo.Children.Add(Check("Показывать логотип", draft, nameof(draft.ShowLogo)));
        logo.Children.Add(ImageEditor("Изображение логотипа", () => draft.LogoImage, data => draft.LogoImage = data));
        logo.Children.Add(Check("Фон под логотипом", draft, nameof(draft.ShowLogoBackground)));
        var scale = new Slider { Minimum = 25, Maximum = 250, TickFrequency = 5, IsSnapToTickEnabled = true,
            SmallChange = 5, LargeChange = 25, Width = 260, IsMoveToPointEnabled = true };
        scale.SetBinding(RangeBase.ValueProperty, Edit(draft, nameof(draft.LogoScale)));
        var percent = KioskUi.Text("");
        percent.Margin = new Thickness(10, 0, 0, 0);
        percent.SetBinding(TextBlock.TextProperty, new Binding("Value") { Source = scale, StringFormat = "{0:0} %" });
        logo.Children.Add(Field("Масштаб логотипа", Row(scale, percent)));
        AddTab("Логотип", logo);
        AddTab("Фон", background);
        tabs.SelectedIndex = 0;
    }

    private void AddTab(string title, UIElement content) =>
        tabs.Items.Add(new TabItem
        {
            Header = title,
            Content = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        });

    private StackPanel LinkEditor(ObservableCollection<KioskLink> links)
    {
        var editor = Group();
        var list = List(links, 96);
        pageLinks = list;
        var fields = Group();
        list.SelectionChanged += (_, _) =>
        {
            QueuePreview();
            fields.Children.Clear();
            if (list.SelectedItem is not KioskLink link)
                return;
            fields.Children.Add(Field("Название", Input(link, nameof(link.Title))));
            fields.Children.Add(Field("Ссылка (например, example.org)", Input(link, nameof(link.Url))));
            fields.Children.Add(ImageEditor("Иконка", () => link.Icon, data => link.Icon = data));
        };
        editor.Children.Add(Field("Кнопки страницы", list));
        editor.Children.Add(Row(
            KioskUi.Button("Добавить ссылку", () =>
            {
                var link = new KioskLink { Title = "Новая ссылка" };
                links.Add(link);
                list.SelectedItem = link;
                status.Text = "";
            }),
            KioskUi.Button("Удалить", () =>
            {
                if (list.SelectedItem is KioskLink selected && (selected.Icon == null || ConfirmGraphics("Удалить ссылку вместе с её значком?")))
                    RemoveSelected(links, list);
            }),
            KioskUi.Button("↑", () => MoveSelected(links, list, -1), "Переместить вверх"),
            KioskUi.Button("↓", () => MoveSelected(links, list, 1), "Переместить вниз")));
        editor.Children.Add(fields);
        if (links.Count > 0)
            list.SelectedIndex = 0;
        return editor;
    }

    private FrameworkElement BackgroundGallery()
    {
        var tiles = new WrapPanel();
        Refresh();
        return Field("Изображение", tiles);

        void Refresh()
        {
            tiles.Children.Clear();
            for (int i = 0; i <= draft.Backgrounds.Count; i++)
            {
                int index = i;
                var tile = new Grid { Width = 84, Height = 84, Margin = new Thickness(0, 0, 8, 8) };
                var source = i == 0 ? KioskUi.VisitorImage("Assets/MenuBackground.jpg") : KioskUi.DecodeImage(draft.Backgrounds[i - 1]);
                var thumbnail = new Border
                {
                    Width = 76, Height = 76, CornerRadius = new CornerRadius(10),
                    Background = new System.Windows.Media.ImageBrush(source) { Stretch = System.Windows.Media.Stretch.UniformToFill },
                    BorderThickness = new Thickness(i == draft.BackgroundIndex ? 4 : 1)
                };
                thumbnail.SetResourceReference(Border.BorderBrushProperty, i == draft.BackgroundIndex ? "Accent" : "Border");
                var select = KioskUi.Button(thumbnail, () =>
                {
                    draft.BackgroundIndex = index;
                    Refresh();
                    QueuePreview();
                }, i == 0 ? "Стандартный фон" : $"Фон {i}");
                select.Padding = new Thickness(0);
                select.Margin = new Thickness(0);
                tile.Children.Add(select);
                if (i > 0)
                {
                    tile.Children.Add(RemoveButton($"Удалить фон {i}", () =>
                    {
                        if (!ConfirmGraphics("Удалить выбранный фон из галереи?"))
                            return;
                        draft.Backgrounds.RemoveAt(index - 1);
                        if (draft.BackgroundIndex == index)
                            draft.BackgroundIndex = 0;
                        else if (draft.BackgroundIndex > index)
                            draft.BackgroundIndex--;
                        Refresh();
                        QueuePreview();
                    }));
                }
                tiles.Children.Add(tile);
            }
            var add = KioskUi.Button(KioskIcons.AddGlyph(34), () => Attempt(() =>
            {
                if (ChooseImage() is not { } file)
                    return;
                draft.Backgrounds.Add(file.Data);
                draft.BackgroundIndex = draft.Backgrounds.Count;
                Refresh();
                QueuePreview();
            }), "Добавить фон");
            add.Width = add.Height = 84;
            add.Margin = new Thickness(0, 0, 0, 8);
            tiles.Children.Add(add);
        }
    }

    private FrameworkElement ImageEditor(string label, Func<string?> read, Action<string?> write)
    {
        var image = new Image { Width = 56, Height = 44, Source = KioskUi.DecodeImage(read()) };
        return Field(label, Row(image, KioskUi.Button("Выбрать файл", () => Attempt(() =>
        {
            if (ChooseImage() is { } file)
            {
                if (read() is { } previous && previous != file.Data && !ConfirmGraphics("Заменить текущее изображение новым?"))
                    return;
                write(file.Data);
                image.Source = file.Image;
                QueuePreview();
            }
        })), KioskUi.Button("Убрать", () =>
        {
            if (read() == null || !ConfirmGraphics($"Удалить изображение «{label}»?"))
                return;
            write(null);
            image.Source = null;
            QueuePreview();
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

    private void QueuePreview() => previewTimer.Start();

    private static void RemoveSelected<T>(ObservableCollection<T> items, ListBox list)
    {
        int index = list.SelectedIndex;
        if (index < 0)
            return;
        items.RemoveAt(index);
        list.SelectedIndex = Math.Min(index, items.Count - 1);
    }

    private void MoveSelected<T>(ObservableCollection<T> items, ListBox list, int direction)
    {
        int index = list.SelectedIndex;
        int target = index + direction;
        if (index < 0 || target < 0 || target >= items.Count)
            return;
        items.Move(index, target);
        list.SelectedIndex = target;
        QueuePreview();
    }

}
