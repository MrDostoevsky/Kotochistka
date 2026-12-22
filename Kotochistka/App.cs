using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Shapes;
using Path = System.IO.Path;
using Forms = System.Windows.Forms;
using Brush = System.Windows.Media.Brush;
using System.Globalization;

partial class Koto : Window
{
    const string bg = "#11131D", panel = "#1B1E2D", soft = "#25293B", muted = "#AFB6CB", white = "#F6F5FF", purple = "#BAA6FF", mint = "#63E3C0", orange = "#FFB184";
    static Brush B(string hex)
    {
        var b = (Brush)new BrushConverter().ConvertFromString(hex);
        b.Freeze();
        return b;
    }

    static Thickness M(double top = 0, double bottom = 0)
    {
        return new Thickness(0, top, 0, bottom);
    }

    static TextBlock T(string s, double size = 14, string color = white, bool bold = false)
    {
        return new TextBlock
        {
            Text = s,
            FontSize = size,
            Foreground = B(color),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
    }

    static Border Card(UIElement c, int pad = 18, string color = panel, int radius = 16)
    {
        return new Border
        {
            Child = c,
            Background = B(color),
            CornerRadius = new CornerRadius(radius),
            Padding = new Thickness(pad)
        };
    }

    static Grid GridOf(params double[] sizes)
    {
        var g = new Grid();
        foreach (double n in sizes)
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = n == 0 ? GridLength.Auto : n < 0 ? new GridLength(-n, GridUnitType.Star) : new GridLength(n) });
        return g;
    }

    static void Put(Grid g, UIElement e, int n)
    {
        Grid.SetColumn(e, n);
        g.Children.Add(e);
    }

    static StackPanel H()
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    static Button Btn(string s, Action click, bool primary = false, bool small = false)
    {
        var b = new Button
        {
            Content = s,
            Foreground = B(primary ? bg : white),
            Background = B(primary ? purple : soft),
            Padding = new Thickness(small ? 12 : 17, small ? 7 : 10, small ? 12 : 17, small ? 7 : 10),
            FontSize = small ? 13 : 14,
            FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center
        };
        b.Click += (o, e) => click();
        return b;
    }

    static UIElement Cat(double w)
    {
        var v = (Viewbox)XamlReader.Parse(@"<Viewbox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Canvas Width='90' Height='80'>
  <Path Fill='#BAA6FF' Data='M9,35 L10,8 Q11,2 17,6 L34,17 Q46,14 56,17 L74,6 Q80,2 80,9 L81,36 Q97,74 45,75 Q-7,74 9,35Z'/>
  <Path Fill='#6854AB' Data='M17,15 L17,28 27,21Z M73,15 L73,28 63,21Z'/>
  <Path Stroke='#191627' StrokeThickness='4' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Data='M24,44 Q29,35 34,44 M56,44 Q61,35 66,44 M36,53 Q40,60 45,53 Q50,60 54,53'/>
  <Path Fill='#191627' Data='M40,47 L50,47 45,54Z'/><Path Stroke='#FFA6C5' StrokeThickness='5' Data='M17,51 L28,51 M62,51 L73,51'/></Canvas></Viewbox>");
        v.Width = w;
        return v;
    }

    static Border Pill(string s, string color)
    {
        var v = Card(T(s, 12, color, true), 0, soft, 8);
        v.Padding = new Thickness(10, 5, 10, 5);
        v.VerticalAlignment = VerticalAlignment.Center;
        return v;
    }

    static string S(long n)
    {
        return Scan.Size(n);
    }

    StackPanel body = new StackPanel(), side = new StackPanel();
    ScrollViewer scroll = new ScrollViewer();
    TextBlock status = T("Готово", 12, muted), heading = T("", 29, white, true), sub = T("", 13, muted);
    Button run;
    List<Button> nav = new List<Button>();
    Scan scan = new Scan(), pending;
    bool busy, cleaning, rulesOk = true;
    int page, mode, limit = 60;
    string folder = Profile.Root;
    string[] titles =
    {
        "Обзор",
        "Что занимает место",
        "Очистка",
        "Рост папок",
        "Защита"
    };
    string[] captions =
    {
        "Свободное место и самые большие папки",
        "Размеры приблизительные. Ссылки и облачные файлы пропускаются.",
        "Только выбранные кэши и старые временные файлы",
        "Сравнение с самым ранним снимком за последние 31 день",
        "Выбери папки, которые нельзя очищать"
    };
    DispatcherTimer tick = new DispatcherTimer();
    ControlTemplate buttonTemplate;
    public Koto()
    {
        Title = "Коточистка · 1.0";
        Width = 1100;
        Height = 764;
        MinWidth = 900;
        MinHeight = 590;
        MaxHeight = SystemParameters.WorkArea.Height;
        Height = Math.Min(Height, MaxHeight);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = B(bg);
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        buttonTemplate = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
   <Border Name='Box' Background='{TemplateBinding Background}' CornerRadius='10' Padding='{TemplateBinding Padding}'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/></Border>
   <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Opacity' Value='0.79'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Opacity' Value='0.6'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='Box' Property='Opacity' Value='0.52'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Button.TemplateProperty, buttonTemplate));
        Resources.Add(typeof(Button), style);
        var root = GridOf(212, -1);
        root.Background = B(bg);
        Content = root;
        var sidebar = new DockPanel
        {
            Margin = new Thickness(16, 25, 16, 19)
        };
        Put(root, Card(sidebar, 0, "#171926", 0), 0);
        var foot = new StackPanel();
        foot.Children.Add(T("●   Только на этом ПК", 13, mint, true));
        var txt = T("Без автоудаления", 12, muted);
        txt.Margin = M(6);
        foot.Children.Add(txt);
        foot.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(foot, Dock.Bottom);
        sidebar.Children.Add(foot);
        sidebar.Children.Add(side);
        var logo = H();
        logo.Children.Add(Cat(39));
        var word = T("Коточистка", 19, white, true);
        word.Margin = new Thickness(8, 0, 0, 0);
        logo.Children.Add(word);
        logo.Margin = new Thickness(4, 0, 0, 40);
        side.Children.Add(logo);
        string[] glyph =
        {
            "\uE9D9",
            "\uE8B7",
            "\uE75C",
            "\uE9D2",
            "\uEA18"
        };
        for (int j = 0; j < 5; j++)
        {
            int n = j;
            var b = Btn("", () =>
            {
                if (page == n)
                    return;
                page = n;
                limit = 60;
                Render();
            });
            var row = H();
            var ico = T(glyph[j], 17);
            ico.FontFamily = new FontFamily("Segoe MDL2 Assets");
            ico.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(ico);
            row.Children.Add(T(n == 1 ? "Анализ дисков" : titles[n], 14, white, true));
            b.Content = row;
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Margin = M(0, 6);
            b.Height = 46;
            nav.Add(b);
            side.Children.Add(b);
        }

        var main = new DockPanel
        {
            Margin = new Thickness(28, 23, 26, 14)
        };
        Put(root, main, 1);
        var header = GridOf(-1, 0);
        var a = new StackPanel();
        a.Children.Add(heading);
        sub.Margin = M(5);
        a.Children.Add(sub);
        Put(header, a, 0);
        run = Btn("Сканировать", () => Start(), true);
        Put(header, run, 1);
        header.Margin = M(0, 22);
        DockPanel.SetDock(header, Dock.Top);
        main.Children.Add(header);
        status.Margin = M(11, 1);
        DockPanel.SetDock(status, Dock.Bottom);
        main.Children.Add(status);
        scroll.Content = body;
        scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        body.Margin = new Thickness(0, 0, 8, 2);
        main.Children.Add(scroll);
        try
        {
            LoadProfile();
        }
        catch
        {
            rulesOk = false;
        }

        Render();
        tick.Interval = TimeSpan.FromMilliseconds(400);
        tick.Tick += (o, e) =>
        {
            if (pending != null)
            {
                status.Text = "Сканирую   ·   " + pending.count.ToString("N0") + " файлов     " + pending.current;
            }
        };
        var clock = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(1)
        };
        clock.Tick += (o, e) =>
        {
            if (!busy)
                try
                {
                    Alerts();
                    if (page == 0)
                        Render(false);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
        };
        {
            Loaded += (o, e) =>
            {
                clock.Start();
                Start();
            };
            Closing += (o, e) =>
            {
                if (cleaning)
                    e.Cancel = true;
            };
        }
    }

    void Info(string text, string color = muted)
    {
        var line = T(text, 14, color);
        line.TextWrapping = TextWrapping.Wrap;
        line.LineHeight = 22;
        line.Margin = M(0, 14);
        body.Children.Add(line);
    }

    void Add(UIElement el, double space = 12)
    {
        var block = (FrameworkElement)el;
        block.Margin = M(0, space);
        body.Children.Add(el);
    }

    async void Start()
    {
        if (busy)
            return;
        run.IsEnabled = false;
        busy = true;
        run.Content = "Сканирую…";
        pending = new Scan();
        tick.Start();
        Render();
        try
        {
            var result = pending;
            await Task.Run(() => result.Run(Cleaner.Data));
            scan = result;
            status.Text = DateTime.Now.ToString("HH:mm") + "   ·   " + scan.count.ToString("N0") + " файлов   ·   Пропущено при чтении: " + scan.missed + "   " + scan.warning;
            Alerts();
        }
        catch (Exception ex)
        {
            status.Text = "Сканирование прервано. " + ex.Message;
        }
        finally
        {
            pending = null;
            tick.Stop();
            busy = false;
            run.IsEnabled = true;
            run.Content = "Обновить";
            Render();
        }
    }

    string lastAlert = "";
    void Alerts()
    {
        string alert;
        try
        {
            alert = String.Join(", ", Scan.Drives().Where(d => d.AvailableFreeSpace < prefs.Threshold(d.Name) * Scan.GB).Select(d => d.Name.Substring(0, 2) + " " + S(d.AvailableFreeSpace)));
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        if (alert != lastAlert && alert != "")
            MessageBox.Show(this, "Мяу, заканчивается место! Свободно на " + alert + ".", "Коточистка", MessageBoxButton.OK, MessageBoxImage.Warning);
        lastAlert = alert;
    }

    void Render(bool top = true)
    {
        if (top)
            scroll.ScrollToHome();
        body.Children.Clear();
        heading.Text = titles[page];
        sub.Text = captions[page];
        for (int i = 0; i < 5; i++)
        {
            nav[i].Background = B(i == page ? "#383051" : "#171926");
            foreach (TextBlock t in ((StackPanel)nav[i].Content).Children)
                t.Foreground = B(i == page ? purple : muted);
        }

        if (page == 0)
            Overview();
        else if (page == 4)
            Protection();
        else if (busy)
        {
            Info(cleaning ? "Идёт очистка. Дождись отчёта." : "Собираю размеры папок. Можно переключаться между разделами.");
        }
        else if (scan.count == 0)
            Info("Запусти сканирование, чтобы увидеть результаты.");
        else if (page == 1)
            Explore();
        else if (page == 2)
            Cleanup();
        else
            Growth();
    }

    Border DriveCard(DriveInfo d)
    {
        long total = d.TotalSize, free = d.AvailableFreeSpace;
        double used = 1 - (double)free / total;
        bool c = Profile.IsSystem(d.Name);
        int threshold = prefs.Threshold(d.Name);
        bool low = free < threshold * Scan.GB;
        string accent = low ? orange : c ? purple : mint;
        var grid = GridOf(104, -1);
        var ring = new Grid
        {
            Width = 90,
            Height = 90,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        ring.Children.Add(new Ellipse { Width = 80, Height = 80, Stroke = B("#333749"), StrokeThickness = 8 });
        double angle = used * Math.PI * 2;
        var f = new PathFigure
        {
            StartPoint = new Point(45, 5)
        };
        f.Segments.Add(new ArcSegment(new Point(45 + 40 * Math.Sin(angle), 45 - 40 * Math.Cos(angle)), new Size(40, 40), 0, used > .5, SweepDirection.Clockwise, true));
        ring.Children.Add(new System.Windows.Shapes.Path { Data = new PathGeometry(new[] { f }), Stroke = B(accent), StrokeThickness = 8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        var pct = T(used.ToString("0%"), 19, white, true);
        pct.HorizontalAlignment = HorizontalAlignment.Center;
        ring.Children.Add(pct);
        Put(grid, ring, 0);
        var s = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        s.Children.Add(T("Диск " + d.Name.Substring(0, 2) + (low ? "   ·   Мало места" : ""), 15, accent, true));
        var n = T(S(free), 27, white, true);
        n.Margin = M(4, 1);
        s.Children.Add(n);
        s.Children.Add(T("свободно из " + S(total), 13, muted));
        Put(grid, s, 1);
        var card = Card(grid, 16);
        card.ToolTip = "Занято " + S(total - free) + ". Предупреждение ниже " + threshold + " ГБ. Открыть анализ";
        card.Cursor = System.Windows.Input.Cursors.Hand;
        card.MouseLeftButtonUp += (o, e) => Go(d.Name);
        return card;
    }

    void Overview()
    {
        var drives = Scan.Drives().ToList();
        for (int i = 0; i < drives.Count; i += 2)
        {
            if (drives.Count == 1)
            {
                Add(DriveCard(drives[0]), 16);
                break;
            }

            var pair = GridOf(-1, 14, -1);
            Put(pair, DriveCard(drives[i]), 0);
            if (i + 1 < drives.Count)
                Put(pair, DriveCard(drives[i + 1]), 2);
            Add(pair, 16);
        }

        var band = GridOf(-1, 0);
        var detail = new StackPanel();
        long sum = scan.cache.Sum(x => x.size);
        detail.Children.Add(T(busy ? (cleaning ? "Очищаю выбранное…" : "Ищу, куда уходит место…") : scan.count == 0 ? "Готов к проверке" : sum > 0 ? "К проверке   ·   " + S(sum) : "Кэши в порядке", 18, mint, true));
        var hint = T("Шейдеры и файлы игр исключены из очистки", 13, muted);
        hint.Margin = M(4);
        detail.Children.Add(hint);
        Put(band, detail, 0);
        var open = Btn("К очистке   →", () =>
        {
            page = 2;
            Render();
        });
        open.IsEnabled = !busy;
        Put(band, open, 1);
        Add(Card(band, 16, "#192B30"), 21);
        var line = GridOf(-1, 0);
        Put(line, T("Самые большие папки", 19, white, true), 0);
        Put(line, Btn("Анализ дисков   →", () =>
        {
            page = 1;
            Render();
        }, false, true), 1);
        Add(line, 12);
        if (scan.count == 0)
        {
            if (busy)
            {
                var bar = new ProgressBar
                {
                    IsIndeterminate = true,
                    Height = 4,
                    Foreground = B(purple),
                    Background = B(soft),
                    BorderThickness = new Thickness(0)
                };
                Add(bar);
                Info("Мяу, первый обход может занять пару минут. Ход проверки виден внизу окна.");
            }

            return;
        }

        var biggest = scan.Largest(scan.dirs).ToList();
        foreach (var x in biggest)
            Row(x, biggest[0].size);
    }

    void Go(string path)
    {
        folder = path;
        page = 1;
        mode = 0;
        limit = 60;
        Render();
    }

    void Open(string path)
    {
        try
        {
            if (!Directory.Exists(path))
                throw new IOException();
            Process.Start("explorer.exe", "\"" + path + "\"");
        }
        catch
        {
            MessageBox.Show(this, "Не удалось открыть папку. Возможно, она перемещена.");
        }
    }

    void Row(Entry x, long max, string value = null, bool drill = true)
    {
        var grid = GridOf(-1, 116, 43);
        var left = new StackPanel();
        var name = T(x.Name, 14, white, true);
        left.Children.Add(name);
        var path = T(x.path, 12, muted);
        path.Margin = M(2);
        left.Children.Add(path);
        left.ToolTip = x.path;
        if (max > 0)
        {
            var track = GridOf(Math.Min(-.0001, -(double)x.size / max), Math.Min(-.0001, -1 + (double)x.size / max));
            track.Background = B("#31364A");
            track.Height = 3;
            track.Margin = M(7);
            Put(track, new Border { Background = B(Profile.IsSystem(x.path) ? purple : mint) }, 0);
            left.Children.Add(track);
        }

        Put(grid, left, 0);
        var measure = T(value ?? S(x.size), 14, value == null ? white : mint, true);
        measure.HorizontalAlignment = HorizontalAlignment.Right;
        Put(grid, measure, 1);
        var b = Btn("↗", () => Open(x.file ? Path.GetDirectoryName(x.path) : x.path), false, true);
        b.FontSize = 16;
        b.Padding = new Thickness(8, 4, 8, 4);
        b.HorizontalAlignment = HorizontalAlignment.Right;
        b.ToolTip = "Открыть в Проводнике";
        Put(grid, b, 2);
        if (drill && !x.file)
        {
            left.Cursor = System.Windows.Input.Cursors.Hand;
            left.MouseLeftButtonUp += (o, e) => Go(x.path);
        }

        var card = Card(grid, 0, panel, 10);
        card.Padding = new Thickness(14, 9, 12, 9);
        Add(card, 6);
    }

    void Explore()
    {
        var buttons = new WrapPanel();
        foreach (var d in Scan.Drives())
        {
            var name = d.Name;
            var b = Btn("Диск " + name.Substring(0, 2), () => Go(name), mode == 0 && folder.StartsWith(name), true);
            b.Margin = new Thickness(0, 0, 8, 5);
            buttons.Children.Add(b);
        }

        for (int i = 1; i <= 2; i++)
        {
            int n = i;
            var b = Btn(n == 1 ? "Файлы от 100 МБ" : "Остатки Steam", () =>
            {
                mode = n;
                limit = 60;
                Render();
            }, mode == n, true);
            b.Margin = new Thickness(0, 0, 8, 5);
            buttons.Children.Add(b);
        }

        Add(buttons, 16);
        IEnumerable<Entry> items;
        if (mode == 0)
        {
            var line = GridOf(0, -1, 0);
            var parent = Directory.GetParent(folder);
            var up = Btn("↑  Выше", () => Go(parent.FullName), false, true);
            up.IsEnabled = parent != null;
            Put(line, up, 0);
            var label = T(folder, 14, mint, true);
            label.Margin = new Thickness(10, 0, 10, 0);
            label.ToolTip = folder;
            Put(line, label, 1);
            Put(line, Btn("Открыть", () => Open(folder), false, true), 2);
            Add(line);
            items = scan.dirs.Concat(scan.big).Where(x => Path.GetDirectoryName(x.path) == folder).OrderByDescending(x => x.size);
            Info("Папки от 1 МБ и файлы от 100 МБ. Нажми на название папки, чтобы заглянуть внутрь.");
        }
        else if (mode == 1)
        {
            items = scan.big;
            Info("Значок справа открывает расположение файла. Системные файлы оставь на месте.");
        }
        else
        {
            items = scan.remains.OrderByDescending(x => x.size);
            Info("Steam не указал эти папки в списке установленных игр этой библиотеки. Внутри могут быть моды и сохранения. Здесь доступен только просмотр.", orange);
        }

        var list = items.ToList();
        if (list.Count == 0)
            Info("Подходящих элементов нет.");
        foreach (var x in list.Take(limit))
            Row(x, list[0].size);
        if (list.Count > limit)
            Add(Btn("Показать ещё", () =>
            {
                limit += 60;
                Render(false);
            }));
    }

    void Growth()
    {
        if (scan.past.Count == 0)
        {
            Info("Первый снимок станет точкой отсчёта. Открой приложение в другой день, чтобы сравнить размеры папок.", mint);
        }
        else
        {
            Info("С " + scan.date.ToString("dd.MM.yyyy") + "  ·  Показан прирост от 10 МБ для папок, попавших в оба снимка. Вложенные папки могут входить в итог родительских папок.");
            var list = scan.dirs.Where(x => scan.past.ContainsKey(x.path) && x.size - scan.past[x.path] >= 10 * Scan.MB && x.path.Length > 3).OrderByDescending(x => x.size - scan.past[x.path]).Take(40).ToList();
            if (list.Count == 0)
                Info("Заметного роста пока нет.");
            foreach (var x in list)
                Row(x, 0, "+" + S(x.size - scan.past[x.path]));
        }

        Info("Снимки сохраняются при сканировании. В них только пути и размеры папок от 32 МБ. Хранятся на этом ПК до 31 дня.");
        Add(Btn("Папка снимков", () => Open(Cleaner.Data)));
    }

    void Protection()
    {
        Settings();
        Info("Очистка работает только с кэшами Chrome, Edge, Discord, веб-интерфейса Steam и файлами .tmp старше 14 дней в корне Temp. Всё остальное доступно только для просмотра.");
        var rules = new StackPanel();
        rules.Children.Add(T("Всегда под защитой", 17, mint, true));
        foreach (var item in new[]
        {
            "Шейдеры NVIDIA, DirectX и игровые кэши",
            "Личные архивы, документы и фотографии",
            "Игры Steam, проекты, загрузки и данные Telegram"
        }

        )
        {
            var r = T("✓    " + item, 14);
            r.Margin = M(10);
            rules.Children.Add(r);
        }

        Add(Card(rules), 20);
        var head = GridOf(-1, 0);
        Put(head, T("Дополнительные исключения", 18, white, true), 0);
        var pick = Btn("+  Добавить папку", Choose, true, true);
        pick.IsEnabled = !busy && rulesOk;
        Put(head, pick, 1);
        Add(head);
        if (!rulesOk)
            Info("Не удалось прочитать исключения. Очистка отключена.", orange);
        if (Cleaner.blocks.Count == 0)
            Info("Можно запретить очистку любой папки и всех её подпапок.");
        foreach (string p in Cleaner.blocks)
        {
            var line = GridOf(-1, 0);
            var text = T(p);
            text.ToolTip = p;
            Put(line, text, 0);
            var remove = Btn("Снять защиту", () => ChangeRule(p, false), false, true);
            remove.IsEnabled = !busy && rulesOk;
            Put(line, remove, 1);
            Add(Card(line, 12));
        }
    }

    void Choose()
    {
        using (var dlg = new Forms.FolderBrowserDialog
        {
            Description = "Какую папку защитить?",
            ShowNewFolderButton = false
        }

        )
        {
            if (dlg.ShowDialog() == Forms.DialogResult.OK)
                ChangeRule(dlg.SelectedPath, true);
        }
    }

    void ChangeRule(string path, bool add)
    {
        var changed = new List<string>(Cleaner.blocks);
        if (add)
        {
            if (changed.Any(x => Cleaner.Under(path, x)))
                return;
            changed.Add(path);
        }
        else
            changed.Remove(path);
        try
        {
            Commit(new Profile { system = prefs.system, other = prefs.other, paths = changed });
        }
        catch
        {
            MessageBox.Show(this, "Изменения не сохранены. Проверь доступ к папке приложения.");
        }
    }

    async void RefreshCaches()
    {
        busy = true;
        run.IsEnabled = false;
        Render();
        try
        {
            await Task.Run(() => scan.Caches());
        }
        catch
        {
            scan.cache.Clear();
            status.Text = "Не удалось обновить кэш. Запусти сканирование.";
        }
        finally
        {
            busy = false;
            run.IsEnabled = true;
            Render();
        }
    }

    void Cleanup()
    {
        if (!rulesOk)
        {
            Info("Не удалось прочитать правила защиты. Очистка заблокирована.", orange);
            return;
        }

        Info("Выбери кэши для удаления. Сначала закрой нужные приложения. Пароли, история браузеров и шейдеры останутся на месте.");
        if (scan.cache.Count == 0)
        {
            Info("Мяу, подходящих файлов нет. Проверь позже.", mint);
            return;
        }

        var header = GridOf(-1, 0);
        var label = T("", 16, mint, true);
        Put(header, label, 0);
        var clean = Btn("Очистить выбранное", Confirm, true);
        Put(header, clean, 1);
        Add(header, 15);
        Action update = () =>
        {
            long sum = scan.cache.Where(x => x.check).Sum(x => x.size);
            label.Text = "Выбрано   ·   " + S(sum);
            clean.IsEnabled = sum > 0;
        };
        foreach (var c in scan.cache)
        {
            bool blocked = true;
            try
            {
                blocked = c.Running();
            }
            catch
            {
            }

            if (blocked)
                c.check = false;
            var line = GridOf(32, -1, 0, 96);
            var cb = new CheckBox
            {
                IsChecked = c.check,
                IsEnabled = !blocked,
                VerticalAlignment = VerticalAlignment.Center,
                LayoutTransform = new ScaleTransform(1.3, 1.3)
            };
            cb.Click += (o, e) =>
            {
                c.check = cb.IsChecked == true;
                update();
            };
            Put(line, cb, 0);
            var txt = new StackPanel();
            txt.Children.Add(T(c.label, 14, white, true));
            var path = T(c.path, 12, muted);
            path.Margin = M(3);
            path.ToolTip = c.path;
            txt.Children.Add(path);
            Put(line, txt, 1);
            if (blocked)
                Put(line, Pill("Открыто", orange), 2);
            else
            {
                txt.Cursor = System.Windows.Input.Cursors.Hand;
                txt.MouseLeftButtonUp += (o, e) =>
                {
                    c.check = !c.check;
                    cb.IsChecked = c.check;
                    update();
                };
            }

            var size = T(S(c.size), 14, white, true);
            size.HorizontalAlignment = HorizontalAlignment.Right;
            Put(line, size, 3);
            Add(Card(line, 13), 8);
        }

        update();
    }

    async void Confirm()
    {
        if (busy || !rulesOk)
            return;
        var list = scan.cache.Where(x => x.check).ToList();
        if (list.Count == 0)
            return;
        string msg = "Удалить без корзины " + S(list.Sum(x => x.size)) + "? Выбрано файлов: " + list.Sum(x => x.files.Count).ToString("N0") + "\n\n" + String.Join("\n", list.Take(12).Select(x => x.label + "  ·  " + S(x.size))) + (list.Count > 12 ? "\nИ ещё " + (list.Count - 12) : "") + "\n\nЗанятые и изменённые файлы будут пропущены.";
        if (MessageBox.Show(this, msg, "Подтверди очистку", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        cleaning = busy = true;
        run.IsEnabled = false;
        status.Text = "Удаляю выбранные файлы…";
        Render();
        var cleaner = new Cleaner();
        try
        {
            await Task.Run(() =>
            {
                foreach (var t in list)
                    cleaner.Clean(t);
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Очистка прервана");
        }
        finally
        {
            cleaning = busy = false;
            run.IsEnabled = true;
        }

        MessageBox.Show(this, "Удалено файлов: " + cleaner.deleted.ToString("N0") + " (" + S(cleaner.bytes) + ").\nПропущено: " + cleaner.skipped.ToString("N0") + ".\nСейчас обновлю размеры папок.", "Коточистка");
        Start();
    }

    [STAThread]
    public static void Main()
    {
        System.Threading.Thread.CurrentThread.CurrentCulture = new CultureInfo("ru-RU");
        var a = new Application();
        using (var mutex = new System.Threading.Mutex(false, "Local\\KotochistkaSingleUser"))
        {
            try
            {
                if (!mutex.WaitOne(0))
                {
                    MessageBox.Show("Коточистка уже открыта.");
                    return;
                }
            }
            catch (System.Threading.AbandonedMutexException)
            {
            }

            a.Run(new Koto());
        }
    }
}
