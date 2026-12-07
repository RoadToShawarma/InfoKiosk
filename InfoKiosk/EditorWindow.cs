using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;

namespace InfoKiosk;

internal sealed partial class EditorWindow : AdministrationWindow
{
    private readonly TabControl tabs = new();
    private readonly System.Windows.Threading.DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private ListBox? pageLinks;
    private int socialIndex;
    private int pageIndex;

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

        var background = Group();
        background.Children.Add(Check("Показывать фоновое изображение", draft, nameof(draft.ShowBackground)));
        background.Children.Add(BackgroundGallery());
        background.Children.Add(BackgroundModes());
        previewTimer.Tick += (_, _) =>
        {
            previewTimer.Stop();
            if (IsVisible && draft.Pages.Count > 0)
                preview(draft, pageIndex, pageLinks?.SelectedIndex ?? 0, socialIndex);
        };
        Binding.AddSourceUpdatedHandler(this, (_, _) => QueuePreview());
        Loaded += (_, _) => QueuePreview();
        Closed += (_, _) => previewTimer.Stop();
        AddTab("Меню и ссылки", MenuEditor());

        var social = Group();
        social.Children.Add(Check("Показывать блок социальных сетей", draft, nameof(draft.ShowSocial)));
        social.Children.Add(SocialEditor());
        AddTab("Соцсети", social);

        var map = Group();
        map.Children.Add(Check("Показывать кнопку карты", draft, nameof(draft.ShowMap)));
        map.Children.Add(Field("Ссылка на организацию на карте", Input(draft, nameof(draft.MapUrl))));
        AddTab("Карта", map);

        var logo = Group();
        logo.Children.Add(Check("Показывать логотип", draft, nameof(draft.ShowLogo)));
        logo.Children.Add(ImageEditor("Изображение логотипа", () => draft.LogoImage, data => draft.LogoImage = data));
        logo.Children.Add(Check("Фон под логотипом", draft, nameof(draft.ShowLogoBackground)));
        logo.Children.Add(ScaleField("Масштаб логотипа", ScaleSlider(draft, nameof(draft.LogoScale))));
        AddTab("Логотип", logo);
        AddTab("Фон", background);
        tabs.SelectedIndex = 0;
    }

    private static Slider ScaleSlider(object source, string property, double minimum = 25, double maximum = 250)
    {
        var scale = new Slider { Minimum = minimum, Maximum = maximum, TickFrequency = 5, IsSnapToTickEnabled = true,
            SmallChange = 5, LargeChange = 25, Width = 260, IsMoveToPointEnabled = true };
        scale.SetBinding(RangeBase.ValueProperty, Edit(source, property));
        return scale;
    }

    private static FrameworkElement ScaleField(string label, Slider scale)
    {
        var percent = KioskUi.Text("");
        percent.Margin = new Thickness(10, 0, 0, 0);
        percent.SetBinding(TextBlock.TextProperty, new Binding("Value") { Source = scale, StringFormat = "{0:0} %" });
        var sliderWidth = double.IsNaN(scale.Width) ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        if (sliderWidth.IsStar)
            percent.MinWidth = 48;
        return Field(label, Columns((scale, sliderWidth), (percent, GridLength.Auto)));
    }

    private void AddTab(string title, UIElement content) =>
        tabs.Items.Add(new TabItem
        {
            Header = title,
            Content = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        });

    private FrameworkElement MenuEditor()
    {
        var menu = Group();
        var details = new StackPanel();
        var pages = new ReorderGallery();
        pages.Moved += (source, destination) =>
        {
            draft.Pages.Move(source, destination);
            Select(destination);
        };
        menu.Children.Add(Field("Страницы меню", pages));
        menu.Children.Add(details);
        Select(0);
        return menu;

        void Select(int selected)
        {
            pageIndex = selected;
            pages.Children.Clear();
            for (int i = 0; i < draft.Pages.Count; i++)
            {
                int index = i;
                var tile = GalleryButton(KioskUi.Text((index + 1).ToString(), 20),
                    $"Страница {index + 1}", () => Select(index), index == selected, round: true);
                var remove = KioskUi.Button(KioskIcons.ActionIcon(KioskIcons.Close, 10), () =>
                {
                    if (!Confirm("Удаление страницы", $"Удалить страницу {index + 1} вместе со всеми её кнопками?", "Удалить"))
                        return;
                    draft.Pages.RemoveAt(index);
                    Select(selected > index ? selected - 1 : Math.Min(selected, draft.Pages.Count - 1));
                }, $"Удалить страницу {index + 1}", round: true);
                remove.Visibility = draft.Pages.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                pages.AddItem(tile, remove);
            }
            pages.Children.Add(GalleryButton(KioskIcons.AddGlyph(26), "Добавить страницу", () =>
            {
                draft.Pages.Add(new MenuPage { Title = $"Страница {draft.Pages.Count + 1}" });
                Select(draft.Pages.Count - 1);
            }, round: true));

            var page = draft.Pages[selected];
            details.Children.Clear();
            details.Children.Add(FontEditor(page));
            details.Children.Add(LinkEditor(page.Links));
            QueuePreview();
        }
    }

    private static Grid Columns(params (FrameworkElement Element, GridLength Width)[] columns)
    {
        var grid = new Grid();
        foreach (var (element, width) in columns)
        {
            Grid.SetColumn(element, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            grid.Children.Add(element);
        }
        return grid;
    }

    private FrameworkElement FontEditor(MenuPage page)
    {
        var family = new ComboBox
        {
            ItemsSource = MenuPage.FontFamilies, SelectedValuePath = "Key",
            ItemTemplate = (DataTemplate)FindResource("FontFamilyItem"), MinHeight = 32
        };
        TextSearch.SetTextPath(family, "Key");
        family.SetBinding(Selector.SelectedValueProperty, Edit(page, nameof(page.FontFamily)));
        var size = Choice(page, nameof(page.FontSize),
            new double[] { 14, 16, 18, 20, 22, 24, 26, 28, 30, 32, 36, 40, 42 }.Append(page.FontSize).Distinct().OrderBy(value => value));
        size.MinWidth = 56;
        var bold = FormatToggle("Ж", "Полужирный", page.FontStyle.Contains("Полужирный"));
        bold.FontWeight = FontWeights.Bold;
        var italic = FormatToggle("К", "Курсив", page.FontStyle.IndexOf("курсив", StringComparison.OrdinalIgnoreCase) >= 0);
        italic.FontStyle = FontStyles.Italic;
        var underline = FormatToggle("U", "Подчёркивание", page.Underline);
        underline.Content = new TextBlock { Text = "U", TextDecorations = TextDecorations.Underline };
        underline.SetBinding(ToggleButton.IsCheckedProperty, Edit(page, nameof(page.Underline)));
        bold.Click += UpdateStyle;
        italic.Click += UpdateStyle;

        var color = new ComboBox
        {
            ItemsSource = MenuPage.FontColors.Select(entry => new
            {
                Name = entry.Key,
                Brush = entry.Value ?? KioskUi.MenuTextBrush(draft.Theme)
            }).ToArray(),
            SelectedValuePath = "Name",
            ItemTemplate = (DataTemplate)FindResource("FontColorItem"),
            MinWidth = 144, MinHeight = 32
        };
        TextSearch.SetTextPath(color, "Name");
        color.SetBinding(Selector.SelectedValueProperty, Edit(page, nameof(page.FontColor)));
        var width = ScaleSlider(page, nameof(page.ButtonWidthPercent), 50, 200);
        var scale = ScaleSlider(page, nameof(page.MenuScalePercent), 50, 200);
        width.Width = scale.Width = double.NaN;
        return Columns((Field("Шрифт", family), new GridLength(1, GridUnitType.Star)),
            (Field("Размер", size), GridLength.Auto), (bold, GridLength.Auto), (italic, GridLength.Auto),
            (underline, GridLength.Auto), (Field("Цвет", color), GridLength.Auto),
            (ScaleField("Ширина кнопок", width), new GridLength(1, GridUnitType.Star)),
            (ScaleField("Масштаб меню", scale), new GridLength(1, GridUnitType.Star)));

        void UpdateStyle(object sender, RoutedEventArgs args)
        {
            int index = (bold.IsChecked == true ? 1 : 0) + (italic.IsChecked == true ? 2 : 0);
            page.FontStyle = MenuPage.FontStyles[index];
            QueuePreview();
        }

        static ToggleButton FormatToggle(string text, string name, bool enabled)
        {
            var toggle = new ToggleButton { Content = text, ToolTip = name, IsChecked = enabled,
                Width = 36, Height = 32, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 8, 3) };
            System.Windows.Automation.AutomationProperties.SetName(toggle, name);
            toggle.SetResourceReference(StyleProperty, "FormatToggle");
            return toggle;
        }
    }

    private StackPanel LinkEditor(ObservableCollection<KioskLink> links)
    {
        var editor = new StackPanel();
        const int buttonSize = 36;
        const int buttonGap = 4;
        var list = List(links, 4 * buttonSize + 3 * buttonGap);
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        list.DisplayMemberPath = nameof(KioskLink.SingleLineTitle);
        pageLinks = list;
        var add = KioskUi.Button(KioskIcons.AddGlyph(18), () =>
        {
            var link = new KioskLink { Title = "Новая ссылка" };
            links.Add(link);
            list.SelectedItem = link;
            list.ScrollIntoView(link);
            status.Text = "";
        }, "Добавить ссылку");
        var remove = KioskUi.Button(KioskIcons.ActionIcon(KioskIcons.Trash, 18), () =>
        {
            if (list.SelectedItem is KioskLink selected && (selected.Icon == null || ConfirmGraphics("Удалить ссылку вместе с её значком?")))
                RemoveSelected(links, list);
        }, "Удалить ссылку");
        var upArrow = KioskIcons.CommandGlyph("BrowserBack", 18);
        var downArrow = KioskIcons.CommandGlyph("BrowserForward", 18);
        upArrow.LayoutTransform = downArrow.LayoutTransform = new RotateTransform(90);
        var up = KioskUi.Button(upArrow, null, "Переместить вверх");
        var down = KioskUi.Button(downArrow, null, "Переместить вниз");
        up.Click += (_, _) => MoveLink(-1);
        down.Click += (_, _) => MoveLink(1);
        var actions = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        foreach (var button in new[] { add, remove, up, down })
        {
            button.Width = button.Height = buttonSize;
            button.Margin = new Thickness(0, 0, 0, button == down ? 0 : buttonGap);
            button.Padding = new Thickness(2);
            button.MinHeight = 0;
            actions.Children.Add(button);
        }
        editor.Children.Add(Field("Кнопки страницы", Columns((list, new GridLength(1, GridUnitType.Star)), (actions, GridLength.Auto))));
        var fields = new StackPanel();
        editor.Children.Add(fields);
        list.SelectionChanged += (_, _) => Refresh();
        list.SelectedIndex = links.Count > 0 ? 0 : -1;
        if (links.Count == 0)
            Refresh();
        return editor;

        void MoveLink(int direction)
        {
            MoveSelected(links, list, direction);
            UpdateActions();
            list.ScrollIntoView(list.SelectedItem);
        }

        void UpdateActions()
        {
            remove.IsEnabled = list.SelectedIndex >= 0;
            up.IsEnabled = list.SelectedIndex > 0;
            down.IsEnabled = list.SelectedIndex >= 0 && list.SelectedIndex + 1 < links.Count;
        }

        void Refresh()
        {
            QueuePreview();
            UpdateActions();
            fields.Children.Clear();
            if (list.SelectedItem is not KioskLink link)
                return;
            var title = Input(link, nameof(link.Title), multiline: true);
            title.TextWrapping = TextWrapping.Wrap;
            var width = new GridLength(1, GridUnitType.Star);
            fields.Children.Add(Columns((Field("Надпись на кнопке", title), width),
                (Field("Ссылка", Input(link, nameof(link.Url))), width)));
            var scale = ScaleSlider(link, nameof(link.IconScale));
            fields.Children.Add(ImageEditor("Иконка", () => link.Icon, data => link.Icon = data, scale, link.BuiltInIcon));
            fields.Children.Add(ScaleField("Масштаб значка", scale));
        }
    }
    private FrameworkElement BackgroundGallery()
    {
        var tiles = new WrapPanel();
        Refresh();
        return Field("Изображение", tiles);

        void Refresh()
        {
            tiles.Children.Clear();
            var builtIns = Enumerable.Range(0, KioskSettings.BuiltInBackgroundCount).Select(i => -i);
            foreach (int index in builtIns.Concat(Enumerable.Range(1, draft.Backgrounds.Count)))
            {
                var tile = new Grid { Width = 84, Height = 84, Margin = new Thickness(0, 0, 8, 8) };
                var source = KioskUi.BackgroundImage(draft, index);
                var thumbnail = new Border
                {
                    Width = 76, Height = 76, CornerRadius = new CornerRadius(10),
                    Background = new System.Windows.Media.ImageBrush(source) { Stretch = System.Windows.Media.Stretch.UniformToFill },
                    BorderThickness = new Thickness(index == draft.BackgroundIndex ? 4 : 1)
                };
                thumbnail.SetResourceReference(Border.BorderBrushProperty, index == draft.BackgroundIndex ? "Accent" : "Border");
                var select = KioskUi.Button(thumbnail, () =>
                {
                    draft.BackgroundIndex = index;
                    Refresh();
                    QueuePreview();
                }, index <= 0 ? $"Стандартный фон {1 - index}" : $"Фон {index}");
                select.Padding = new Thickness(0);
                select.Margin = new Thickness(0);
                tile.Children.Add(select);
                if (index > 0)
                {
                    tile.Children.Add(RemoveButton($"Удалить фон {index}", () =>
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

    private FrameworkElement ImageEditor(string label, Func<string?> read, Action<string?> write, Slider? scale = null,
        string? builtInIcon = null)
    {
        var image = new Image { Width = 56, Height = scale != null ? 56 : 44, Source = KioskUi.DecodeImage(read()) };
        var transform = new ScaleTransform();
        var preview = new Grid();
        if (scale != null)
        {
            transform.ScaleX = transform.ScaleY = scale.Value / 100;
            scale.ValueChanged += (_, e) => transform.ScaleX = transform.ScaleY = e.NewValue / 100;
            preview.Clip = new EllipseGeometry(new Point(28, 28), 28, 28);
            if (draft.Theme == "Ночная")
                preview.Background = Brushes.White;
            else
                preview.SetResourceReference(Panel.BackgroundProperty, "Accent");
        }
        preview.Children.Add(image);
        void ShowImage(ImageSource? source)
        {
            image.Source = source;
            if (scale != null)
            {
                preview.Children.Clear();
                var glyph = source == null ? KioskIcons.PageLinkGlyph(builtInIcon ?? KioskIcons.Default, 56 * 0.64, draft) : image;
                glyph.RenderTransformOrigin = new Point(0.5, 0.5);
                glyph.RenderTransform = transform;
                preview.Children.Add(glyph);
            }
        }
        preview.Width = 56;
        preview.Height = image.Height;
        ShowImage(image.Source);
        return Field(label, Row(preview, KioskUi.Button("Выбрать файл", () => Attempt(() =>
        {
            if (ChooseImage() is { } file)
            {
                if (read() is { } previous && previous != file.Data && !ConfirmGraphics("Заменить текущее изображение новым?"))
                    return;
                write(file.Data);
                ShowImage(file.Image);
                QueuePreview();
            }
        })), KioskUi.Button("Убрать", () =>
        {
            if (read() == null || !ConfirmGraphics($"Удалить изображение «{label}»?"))
                return;
            write(null);
            ShowImage(null);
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
