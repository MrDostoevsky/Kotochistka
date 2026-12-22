using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

class Profile
{
    public int system = 15, other = 20;
    public List<string> paths = new List<string>();
    public static string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string Root = Path.GetPathRoot(Environment.SystemDirectory);
    public static string Location
    {
        get
        {
            return Path.Combine(Cleaner.Data, "settings.koto");
        }
    }

    public static bool IsSystem(string p)
    {
        return p.StartsWith(Root, StringComparison.OrdinalIgnoreCase);
    }

    public int Threshold(string drive)
    {
        return IsSystem(drive) ? system : other;
    }

    static string Pack(string p)
    {
        if (Cleaner.Under(p, Home))
            return "@home" + p.Substring(Home.Length);
        return IsSystem(p) ? "@system" + p.Substring(2) : p;
    }

    public static string Decode(string p)
    {
        if (p == "@home" || p.StartsWith(@"@home\"))
            p = Home + p.Substring(5);
        else if (p.StartsWith(@"@system\"))
            p = Root + p.Substring(8);
        if (p.Length < 3 || p.Length > 255 || p[1] != ':' || p[2] != '\\' || p.IndexOf(':', 2) >= 0 || p.IndexOfAny(new[] { '*', '?', '|', '"', '<', '>' }) >= 0 || p.Any(char.IsControl) || !String.Equals(Path.GetFullPath(p), p, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Проверь путь исключения.");
        return p;
    }

    public static int Number(string s)
    {
        int value;
        if (!int.TryParse(s, out value) || value < 0 || value > 100000)
            throw new InvalidDataException("Введи целое число от 0 до 100000 ГБ.");
        return value;
    }

    public static Profile Read(string file)
    {
        if (new FileInfo(file).Length > 262144)
            throw new InvalidDataException("Слишком большой профиль.");
        var a = File.ReadAllLines(file, new UTF8Encoding(false, true));
        if (a.Length < 3 || a[0] != "Kotochistka/1" || !a[1].StartsWith("system=") || !a[2].StartsWith("other="))
            throw new InvalidDataException("Неверный формат профиля.");
        var cfg = new Profile
        {
            system = Number(a[1].Substring(7)),
            other = Number(a[2].Substring(6))
        };
        foreach (string line in a.Skip(3))
        {
            if (!line.StartsWith("protect="))
                throw new InvalidDataException("Неизвестный параметр.");
            cfg.paths.Add(Decode(line.Substring(8)));
        }

        return cfg;
    }

    public void Save(string p)
    {
        var lines = new List<string>
        {
            "Kotochistka/1",
            "system=" + system,
            "other=" + other
        };
        lines.AddRange(paths.Select(x => "protect=" + Pack(Decode(x))));
        string temp = p + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllLines(temp, lines, Encoding.UTF8);
        Read(temp);
        if (File.Exists(p))
            File.Replace(temp, p, null);
        else
            File.Move(temp, p);
    }
}

partial class Koto
{
    Profile prefs = new Profile();
    void LoadProfile()
    {
        Directory.CreateDirectory(Cleaner.Data);
        if (File.Exists(Profile.Location))
            prefs = Profile.Read(Profile.Location);
        else if (File.Exists(Cleaner.Rules))
            prefs.paths = File.ReadAllLines(Cleaner.Rules).Where(x => x.Trim() != "").Select(Profile.Decode).ToList();
        Cleaner.blocks = prefs.paths;
    }

    void Commit(Profile next)
    {
        next.Save(Profile.Location);
        prefs = next;
        Cleaner.blocks = next.paths;
        foreach (var t in scan.cache)
            t.check = false;
        lastAlert = "";
        RefreshCaches();
    }

    void Export()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = "MySettings.koto",
            DefaultExt = ".koto",
            Filter = "Профиль Коточистки|*.koto"
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            prefs.Save(dialog.FileName);
            MessageBox.Show(this, "Профиль сохранён. Оставь его в личном хранилище, он содержит пути исключений.");
        }
        catch (Exception e)
        {
            MessageBox.Show(this, e.Message);
        }
    }

    void Import()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Профиль Коточистки|*.koto"
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            var next = Profile.Read(dialog.FileName);
            var drives = Scan.Drives().Select(d => d.Name).ToList();
            foreach (string old in next.paths.Select(x => Path.GetPathRoot(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())
            {
                if (Profile.IsSystem(old))
                    continue;
                var window = new Window
                {
                    Owner = this,
                    Title = "Перенос исключений",
                    Width = 455,
                    Height = 205,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Background = B(bg),
                    ResizeMode = ResizeMode.NoResize
                };
                var stack = new StackPanel
                {
                    Margin = new Thickness(20)
                };
                stack.Children.Add(T("Где теперь папки с диска " + old + " ?", 16, white, true));
                var picker = new ComboBox
                {
                    Margin = M(15, 15),
                    FontSize = 15,
                    ItemsSource = new[]
                    {
                        old
                    }.Concat(drives).Distinct().ToList(),
                    SelectedIndex = 0
                };
                stack.Children.Add(picker);
                stack.Children.Add(Btn("Продолжить", () => window.DialogResult = true, true));
                window.Content = stack;
                if (window.ShowDialog() != true)
                    return;
                next.paths = next.paths.Select(x => x.StartsWith(old, StringComparison.OrdinalIgnoreCase) ? (string)picker.SelectedItem + x.Substring(old.Length) : x).ToList();
            }

            next.paths = next.paths.Concat(prefs.paths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            string note = "Пороги в ГБ   ·   Система " + next.system + "   /   Другие " + next.other + "\nИсключений после объединения: " + next.paths.Count + "\n\n" + String.Join("\n", next.paths.Take(8)) + (next.paths.Count > 8 ? "\n…" : "") + "\n\nПрименить профиль?";
            if (MessageBox.Show(this, note, "Импорт", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                Commit(next);
        }
        catch (Exception e)
        {
            MessageBox.Show(this, e.Message, "Ошибка профиля");
        }
    }

    void Settings()
    {
        var s = new StackPanel();
        s.Children.Add(T("Предупреждения о свободном месте", 17, white, true));
        var line = H();
        line.Margin = M(12, 12);
        var fields = new List<TextBox>();
        foreach (int n in new[]
        {
            prefs.system,
            prefs.other
        }

        )
        {
            line.Children.Add(T(fields.Count == 0 ? "Система, ГБ" : "Другие, ГБ", 14, muted));
            var box = new TextBox
            {
                Text = n.ToString(),
                FontSize = 15,
                Width = 68,
                Padding = new Thickness(5),
                Margin = new Thickness(8, 0, 18, 0)
            };
            fields.Add(box);
            line.Children.Add(box);
        }

        var apply = Btn("Сохранить", () =>
        {
            try
            {
                Commit(new Profile { system = Profile.Number(fields[0].Text), other = Profile.Number(fields[1].Text), paths = prefs.paths });
            }
            catch (Exception e)
            {
                MessageBox.Show(this, e.Message);
            }
        }, true, true);
        line.Children.Add(apply);
        s.Children.Add(line);
        s.Children.Add(T("Проверка раз в минуту при открытом окне. 0 отключает предупреждение.", 13, muted));
        var actions = H();
        actions.Margin = M(16);
        var save = Btn("Экспорт профиля", Export, false, true);
        save.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(save);
        actions.Children.Add(Btn("Импорт профиля", Import, false, true));
        s.Children.Add(actions);
        s.IsEnabled = !busy && rulesOk;
        Add(Card(s));
        Info("Профиль .koto переносит пороги и исключения. История дисков остаётся на этом компьютере.");
    }
}
