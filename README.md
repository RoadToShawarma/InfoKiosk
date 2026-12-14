# InfoKiosk

[Русский](#русский) · [English](#english)

## Русский

InfoKiosk превращает сенсорный терминал с Windows в полноэкранное меню для посетителей. Одним нажатием посетитель может открыть сайт, перейти на страницу организации в соцсети или посмотреть её расположение на карте. Меню и оформление администратор меняет прямо на терминале.

### Установка

Выберите ZIP в [GitHub Releases][releases] по версии и разрядности Windows.

| Архив | Целевая система | Что установить на терминале |
| --- | --- | --- |
| `Legacy-x86.zip` | Windows 7 SP1 (включая Starter SP1) / 8.1, 32 бита | [.NET Framework 4.8][net48] |
| `Legacy-x64.zip` | Windows 7 SP1 / 8.1, 64 бита | [.NET Framework 4.8][net48] |
| `Modern-x86.zip` | Windows 10 22H2, 32 бита | [.NET Desktop Runtime 10 x86][net10] и [WebView2 Evergreen][evergreen] |
| `Modern-x64.zip` | Windows 10 22H2 / Windows 11, 64 бита | [.NET Desktop Runtime 10 x64][net10] и [WebView2 Evergreen][evergreen] |

1. Установите компоненты из таблицы. В оба архива Legacy уже входит WebView2 Fixed Version Runtime **109.0.1518.78** нужной разрядности. На чистой Windows 7 SP1 для установки компонентов с подписью SHA-2 могут потребоваться обновления [KB4490628][kb4490628] и [KB4474419][kb4474419].
2. Распакуйте архив целиком в постоянную папку, куда учётная запись киоска может записывать файлы.
3. Запустите **`InfoKiosk.exe` из корня распакованной папки**. Рядом с ним должен находиться каталог `Data` с файлами приложения.

### Первое меню

1. На пустом главном экране нажмите **+**, чтобы открыть **«Редактор»**. На вкладке **«Меню и ссылки»** добавьте кнопку, укажите название и адрес сайта. Можно ввести `example.org/catalog` — при сохранении приложение добавит `https://`.
2. Нажмите **«Сохранить»**, затем нажмите новую кнопку в меню. Сайт откроется во встроенном браузере. Стрелки прокручивают страницу. Чтобы ввести текст, коснитесь поля ввода и нажмите значок клавиатуры. Экранная клавиатура поддерживает русскую и английскую раскладки.
3. Чтобы вернуться к редактированию, закройте сайт и щёлкните правой кнопкой мыши по главному меню. Здесь доступны **«Редактор»** и **«Параметры»**. Сочетание **Ctrl+Shift+F12** на главном экране открывает «Параметры».

### Оформление и управление

- **Меню.** Распределите ссылки по страницам, выберите значки, шрифт и ширину кнопок. Общий фон и логотип задаются в редакторе. Изменения можно увидеть в главном меню до сохранения.
- **Соцсети и карта.** Добавьте кнопки профилей организации и ссылку на её карточку в 2ГИС, Яндекс Картах или Google Картах. На экране карты есть отдельные кнопки перемещения и масштаба.
- **Параметры терминала.** Выберите цветовую схему и заголовок браузера, задайте пароль администратора или включите автозапуск при входе текущего пользователя в Windows.
- **Доступ к сайтам.** Можно запрещать отдельные домены или разрешать переходы только на выбранные сайты. Правило домена распространяется на поддомены, а запрет имеет приоритет. Сайты из меню и соцсетей можно автоматически включать в список разрешённых. Правила применяются к переходам, в том числе к перенаправлениям и вложенным страницам. Изображения и скрипты разрешённой страницы загружает браузер.

### Перенос настроек

В «Параметрах» экспортируйте конфигурацию в JSON. В файл входят страницы меню, ссылки, фоновые изображения, значки и логотип. На другом терминале импортируйте JSON и нажмите **«Сохранить»**. Пароль администратора задаётся отдельно на каждом терминале. При импорте сохраняется его текущий пароль.

В установленной копии файл `settings.json` и папка пользовательских изображений `Assets` находятся рядом с корневым `InfoKiosk.exe`. Для переноса уже настроенной сборки на терминал той же платформы можно скопировать папку киоска целиком.

### Сборка и выпуск

На компьютере с Windows установите .NET SDK 10 и .NET Framework 4.8 Targeting Pack. Из корня репозитория запустите:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Publish-InfoKiosk.ps1
```

Скрипт создаёт в `artifacts` четыре папки и четыре одноимённых ZIP-архива из таблицы выше. При сборке Legacy NuGet загружает WebView2 нужной разрядности, а публикация помещает его в `Data\WebView2Runtime`. Архивы формируются отдельно от папок, в которых запускался киоск, поэтому локальные настройки терминала в выпуск не попадут.

Версия выпуска задаётся свойством `Version` в [файле проекта][project]. Перед публикацией распакуйте ZIP на целевой системе, откройте сайт из меню и проверьте, что настройки сохраняются после перезапуска. Для выпуска создайте тег с версией приложения (например, `v1.0.0`) и приложите четыре ZIP к GitHub Release.

## English

InfoKiosk turns a Windows touchscreen into a full-screen visitor menu. Visitors can tap a button to open a website, visit an organization’s social profile or find its location on a map. Administrators edit the menu and its appearance directly on the terminal. The interface is in Russian. The steps below include the labels you will see on screen.

### Installation

Choose a ZIP from [GitHub Releases][releases] that matches the terminal’s Windows version and architecture.

| Archive | Target system | Install on the terminal |
| --- | --- | --- |
| `Legacy-x86.zip` | Windows 7 SP1 (including Starter SP1) / 8.1, 32-bit | [.NET Framework 4.8][net48] |
| `Legacy-x64.zip` | Windows 7 SP1 / 8.1, 64-bit | [.NET Framework 4.8][net48] |
| `Modern-x86.zip` | Windows 10 22H2, 32-bit | [.NET Desktop Runtime 10 x86][net10] and [WebView2 Evergreen][evergreen] |
| `Modern-x64.zip` | Windows 10 22H2 / Windows 11, 64-bit | [.NET Desktop Runtime 10 x64][net10] and [WebView2 Evergreen][evergreen] |

1. Install the prerequisites listed above. Both Legacy archives include WebView2 Fixed Version Runtime **109.0.1518.78** for their architecture. A fresh Windows 7 SP1 installation may need [KB4490628][kb4490628] and [KB4474419][kb4474419] to install SHA-2-signed components.
2. Extract the entire archive to a permanent folder where the kiosk’s Windows account can write files.
3. Run **`InfoKiosk.exe` from the top level of the extracted folder**. Keep the `Data` folder containing the application files alongside it.

### Create your first menu

1. On the empty home screen, tap **+** to open the editor (**Редактор**). On the menu and links tab (**Меню и ссылки**), add a button and enter its label and website address. You can enter `example.org/catalog`. The app adds `https://` when you save.
2. Tap **Сохранить** (Save), then tap the new menu button. The site opens in the built-in browser. Use the arrows to scroll. To type, tap a text field and then the keyboard icon. The on-screen keyboard has Russian and English layouts.
3. To edit the menu again, close the site and right-click the home screen. Choose **Редактор** (Editor) or **Параметры** (Settings). **Ctrl+Shift+F12** also opens Settings from the home screen.

### Appearance and administration

- **Menu.** Organize links into pages and choose icons, fonts and button widths. Set a shared background and logo in the editor. The home screen previews your changes before you save.
- **Social profiles and maps.** Add buttons for the organization’s social profiles and a link to its listing on 2GIS, Yandex Maps or Google Maps. The map has dedicated pan and zoom buttons.
- **Terminal settings.** Choose a color scheme and browser title, set an administrator password or start InfoKiosk automatically when the current user signs in to Windows.
- **Website access.** Block individual domains or limit navigation to approved sites. Domain rules cover subdomains, and blocked domains take precedence. Menu and social links can be added to the allowlist automatically. Rules apply to navigation, including redirects and embedded pages. The browser handles resources such as images and scripts on allowed pages.

### Transfer settings

Export the configuration to JSON from Settings. The file includes menu pages, links, background images, icons and the logo. Import it on another terminal and select **Сохранить** (Save). Each terminal keeps its own administrator password when you import a configuration.

In a deployed copy, `settings.json` and the `Assets` folder for custom images sit alongside the top-level `InfoKiosk.exe`. To move a configured installation to another terminal on the same platform, you can copy the entire kiosk folder.

### Build and release

Install the .NET 10 SDK and the .NET Framework 4.8 Targeting Pack on a Windows machine. Run the following command from the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Publish-InfoKiosk.ps1
```

The script creates four folders under `artifacts` and a matching ZIP for each build listed above. For Legacy builds, NuGet restores WebView2 for the selected architecture and the publish step places it in `Data\WebView2Runtime`. The script assembles the archives in a separate directory so local kiosk settings stay out of the release.

Set the release version using the `Version` property in the [project file][project]. Before publishing, extract the ZIP on the target system, open a site from the menu and check that settings survive a restart. Tag the release with the application version (for example, `v1.0.0`) and attach the four ZIP files to the GitHub Release.

[releases]: https://github.com/RoadToShawarma/InfoKiosk/releases
[project]: InfoKiosk/InfoKiosk.csproj
[net48]: https://dotnet.microsoft.com/download/dotnet-framework/net48
[net10]: https://dotnet.microsoft.com/download/dotnet/10.0
[evergreen]: https://developer.microsoft.com/microsoft-edge/webview2/#download-section
[kb4490628]: https://www.catalog.update.microsoft.com/Search.aspx?q=KB4490628
[kb4474419]: https://www.catalog.update.microsoft.com/Search.aspx?q=KB4474419
