using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Globalization;

class Entry
{
    public string path;
    public long size;
    public bool file;
    public string Name
    {
        get
        {
            return Path.GetFileName(path.TrimEnd('\\'));
        }
    }

    public Entry(string p, long n, bool f = false)
    {
        path = p;
        size = n;
        file = f;
    }
}

class Cache : Entry
{
    public string label, apps;
    public bool temp, check;
    public List<Tuple<string, long, long>> files = new List<Tuple<string, long, long>>();
    public Cache(string title, string p, string processes, bool t = false) : base(p, 0)
    {
        label = title;
        apps = processes;
        temp = t;
    }

    public bool Running()
    {
        foreach (var name in apps.Split(','))
        {
            if (name == "")
                continue;
            var ps = Process.GetProcessesByName(name);
            foreach (var proc in ps)
                proc.Dispose();
            if (ps.Length > 0)
                return true;
        }

        return false;
    }
}

class Cleaner
{
    public static string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string Data = Path.Combine(Local, "Kotochistka");
    public static List<string> blocks = new List<string>();
    public static string Rules
    {
        get
        {
            return Path.Combine(Data, "protected.txt");
        }
    }

    public static bool Under(string child, string parent)
    {
        return (child.TrimEnd('\\') + "\\").StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    public static bool Safe(string p)
    {
        try
        {
            if (!Path.IsPathRooted(p) || !String.Equals(Path.GetFullPath(p), p, StringComparison.OrdinalIgnoreCase))
                return false;
            for (var d = new DirectoryInfo(p); d != null; d = d.Parent)
                if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0)
                    return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool Protected(string p)
    {
        return blocks.Any(x => Under(p, x)) || Regex.IsMatch(p, @"\\(NVIDIA|GPUCache|D3DSCache|DXCache|GLCache|ShaderCache|shadercache|GrShaderCache|DawnCache|SteamApps|Downloads|Documents|Saves)(\\|[ ._-]|$)", RegexOptions.IgnoreCase);
    }

    public static List<Cache> Targets()
    {
        var list = new List<Cache>();
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        foreach (var app in new[]
        {
            "Chrome",
            "Edge"
        }

        )
        {
            string dir = Local + (app == "Chrome" ? @"\Google\Chrome" : @"\Microsoft\Edge") + @"\User Data";
            if (!Safe(dir))
                continue;
            try
            {
                foreach (string profile in Directory.GetDirectories(dir))
                {
                    string name = Path.GetFileName(profile);
                    if (!Regex.IsMatch(name, @"^(Default|Profile [0-9]+)$"))
                        continue;
                    foreach (string folder in new[]
                    {
                        "Cache",
                        "Code Cache"
                    }

                    )
                        list.Add(new Cache(app + " · " + name + " · " + folder, profile + "\\" + folder, app == "Chrome" ? "chrome" : "msedge"));
                }
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (IOException)
            {
            }
        }

        foreach (var folder in new[]
        {
            "Cache",
            "Code Cache"
        }

        )
        {
            list.Add(new Cache("Discord · " + folder, roaming + @"\discord\" + folder, "Discord,DiscordCanary,DiscordPTB"));
            list.Add(new Cache("Steam · " + folder, Local + @"\Steam\htmlcache\Default\" + folder, "steam,steamwebhelper"));
        }

        list.Add(new Cache("Временные .tmp старше 14 дней", Local + @"\Temp", "", true));
        return list;
    }

    public static bool Eligible(Cache t, FileInfo f)
    {
        if ((f.Attributes & (FileAttributes.ReparsePoint | FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.Offline)) != 0 || Protected(f.FullName))
            return false;
        if (t.temp)
            return f.DirectoryName.Equals(t.path, StringComparison.OrdinalIgnoreCase) && f.Extension.Equals(".tmp", StringComparison.OrdinalIgnoreCase) && f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-14);
        return Under(f.FullName, t.path) && !Regex.IsMatch(f.Extension, @"^\.(exe|dll|lnk|zip|rar|7z|mp4|mov|psd|docx?|xlsx?|pdf|jpg|png|sav|gguf|iso|msi)$", RegexOptions.IgnoreCase);
    }

    public static void Inspect(Cache t, string p)
    {
        if (!Safe(p) || Protected(p) || !Under(p, t.path))
            return;
        try
        {
            foreach (var f in new DirectoryInfo(p).EnumerateFiles())
            {
                if (Eligible(t, f))
                {
                    t.files.Add(Tuple.Create(f.FullName, f.Length, f.LastWriteTimeUtc.Ticks));
                    t.size += f.Length;
                }
            }

            if (!t.temp)
                foreach (string child in Directory.GetDirectories(p))
                    Inspect(t, child);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public long deleted, skipped, bytes;
    public void Clean(Cache t)
    {
        var known = Targets().FirstOrDefault(x => x.path == t.path && x.temp == t.temp);
        if (known == null || !t.check || known.Running() || !Safe(t.path))
        {
            skipped += t.files.Count;
            return;
        }

        foreach (var record in t.files)
        {
            try
            {
                var f = new FileInfo(record.Item1);
                if (!Safe(f.DirectoryName) || !Eligible(known, f) || f.Length != record.Item2 || f.LastWriteTimeUtc.Ticks != record.Item3)
                {
                    skipped++;
                    continue;
                }

                using (var fs = File.Open(f.FullName, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                }

                File.Delete(f.FullName);
                deleted++;
                bytes += record.Item2;
            }
            catch (IOException)
            {
                skipped++;
            }
            catch (UnauthorizedAccessException)
            {
                skipped++;
            }
        }
    }
}

class Scan
{
    public const long MB = 1048576, GB = 1073741824;
    public static string Size(long n)
    {
        return n >= GB ? ((double)n / GB).ToString("0.#") + " ГБ" : n >= MB ? ((double)n / MB).ToString("0.#") + " МБ" : n > 0 ? Math.Ceiling(n / 1024d).ToString() + " КБ" : "0 Б";
    }

    public List<Entry> dirs = new List<Entry>(), big = new List<Entry>(), remains = new List<Entry>();
    public List<Cache> cache = new List<Cache>();
    public Dictionary<string, long> past = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    public DateTime date;
    public volatile string current = "";
    public volatile int count;
    public int missed;
    public string warning = "";
    public static IEnumerable<DriveInfo> Drives()
    {
        foreach (var d in DriveInfo.GetDrives().OrderByDescending(x => Profile.IsSystem(x.Name)))
        {
            bool ready;
            try
            {
                ready = d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0;
            }
            catch
            {
                continue;
            }

            if (ready)
                yield return d;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetCompressedFileSizeW(string file, out uint hi);
    public static long Actual(FileInfo fi)
    {
        if ((fi.Attributes & (FileAttributes.SparseFile | FileAttributes.Compressed)) != 0)
        {
            uint hi;
            uint lo = GetCompressedFileSizeW(fi.FullName, out hi);
            if (lo != uint.MaxValue)
                return ((long)hi << 32) + lo;
        }

        return fi.Length;
    }

    public long Walk(DirectoryInfo d)
    {
        long total = 0;
        current = d.FullName;
        try
        {
            foreach (var i in d.EnumerateFileSystemInfos())
            {
                if ((i.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    continue;
                if (i is DirectoryInfo)
                    total += Walk((DirectoryInfo)i);
                else
                {
                    long n = Actual((FileInfo)i);
                    total += n;
                    count++;
                    if (n >= 100 * MB)
                        big.Add(new Entry(i.FullName, n, true));
                }
            }
        }
        catch (IOException)
        {
            missed++;
        }
        catch (UnauthorizedAccessException)
        {
            missed++;
        }

        if (total >= MB)
            dirs.Add(new Entry(d.FullName, total));
        return total;
    }

    public void FindSteam()
    {
        foreach (var lib in dirs.Where(e => e.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFiles(lib.path, "appmanifest_*.acf"))
                {
                    var fi = new FileInfo(f);
                    if (fi.Length > 2000000 || (fi.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;
                    var m = Regex.Match(File.ReadAllText(f), @"""installdir""\s+""([^""]+)""", RegexOptions.IgnoreCase);
                    if (m.Success)
                        names.Add(m.Groups[1].Value);
                }

                if (names.Count == 0)
                    continue;
                var common = Path.Combine(lib.path, "common");
                remains.AddRange(dirs.Where(e => String.Equals(Path.GetDirectoryName(e.path), common, StringComparison.OrdinalIgnoreCase) && !names.Contains(e.Name)));
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    public void History(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var today = DateTime.Today;
            string prior = null;
            foreach (string path in Directory.GetFiles(folder, "sizes-????????.tsv").OrderBy(x => x))
            {
                DateTime dt;
                if (!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(path).Substring(6), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                    continue;
                if (dt < today.AddDays(-31))
                {
                    File.Delete(path);
                    continue;
                }

                if (dt < today && prior == null)
                {
                    prior = path;
                    date = dt;
                }
            }

            if (prior != null)
                foreach (string line in File.ReadLines(prior))
                {
                    string[] cols = line.Split('\t');
                    long n;
                    if (cols.Length == 2 && long.TryParse(cols[0], out n) && n >= 0)
                        past[cols[1]] = n;
                }

            string file = Path.Combine(folder, "sizes-" + today.ToString("yyyyMMdd") + ".tsv");
            using (var sw = new StreamWriter(file + ".tmp", false, Encoding.UTF8))
                foreach (var e in dirs.Where(x => x.size >= 32 * MB))
                    sw.WriteLine(e.size + "\t" + e.path);
            if (File.Exists(file))
                File.Replace(file + ".tmp", file, null);
            else
                File.Move(file + ".tmp", file);
        }
        catch (Exception)
        {
            warning = "Не удалось обновить историю размеров.";
        }
    }

    public void Caches()
    {
        var list = Cleaner.Targets();
        foreach (var t in list)
            Cleaner.Inspect(t, t.path);
        cache = list.Where(x => x.size > 0).OrderByDescending(x => x.size).ToList();
    }

    public void Run(string folder)
    {
        foreach (var d in Drives())
            Walk(d.RootDirectory);
        current = "Сравниваю папки";
        dirs = dirs.OrderByDescending(x => x.size).ToList();
        big = big.OrderByDescending(x => x.size).ToList();
        FindSteam();
        Caches();
        History(folder);
    }

    public IEnumerable<Entry> Largest(IEnumerable<Entry> items)
    {
        var result = new List<Entry>();
        foreach (var e in items)
        {
            if (e.path.Length <= 3 || result.Any(a => Cleaner.Under(e.path, a.path) || Cleaner.Under(a.path, e.path)))
                continue;
            if (Regex.IsMatch(e.path, @"^.:\\(Users(\\[^\\]+(\\AppData(\\(Local|LocalLow|Roaming))?)?)?|Steam(\\steamapps(\\common)?)?|Program Files( \(x86\))?|ProgramData)$", RegexOptions.IgnoreCase))
                continue;
            result.Add(e);
            if (result.Count == 8)
                break;
        }

        return result;
    }
}
