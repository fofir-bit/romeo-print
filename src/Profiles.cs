using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RomeoPrint;

public enum FitMode
{
    /// <summary>Stretch the file to the exact paper size (Canva design made at the paper size).</summary>
    FillPaper,
    /// <summary>Keep proportions, fit inside the paper (may leave white strips).</summary>
    FitInside,
    /// <summary>Keep proportions, cover the whole paper (may crop edges).</summary>
    Cover,
    /// <summary>Print at the file's own physical size (PDF page size), centred. For sublimation layouts.</summary>
    ActualSize,
}

public sealed class PrintProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Button text, e.g. "ברכון 10x15 ללא שוליים".</summary>
    public string Name { get; set; } = "";
    /// <summary>Group shown above the buttons, e.g. "Epson L8050".</summary>
    public string Group { get; set; } = "";
    /// <summary>Windows printer name, exactly as in Windows "Printers &amp; scanners".</summary>
    public string PrinterName { get; set; } = "";
    /// <summary>Driver settings (DEVMODE) captured from the printer's own settings dialog, base64.</summary>
    public string? DevMode { get; set; }
    public FitMode Fit { get; set; } = FitMode.FillPaper;
    /// <summary>Rotate the file automatically when its orientation differs from the paper.</summary>
    public bool AutoRotate { get; set; } = true;
    /// <summary>Extra mirror done by this program (only if the driver's Mirror Image option is not used).</summary>
    public bool MirrorInApp { get; set; }
    public int DefaultCopies { get; set; } = 1;
    /// <summary>What to set in the driver dialog (copied from the Mac preset).</summary>
    public string Notes { get; set; } = "";
    /// <summary>Hex colour of the button.</summary>
    public string Color { get; set; } = "#7A1F3D";

    [JsonIgnore] public bool IsReady => !string.IsNullOrWhiteSpace(PrinterName) && !string.IsNullOrEmpty(DevMode);
}

public sealed class ProfileFile
{
    public int Version { get; set; } = 1;
    public List<PrintProfile> Profiles { get; set; } = new();
}

public static class ProfileStore
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DataDir
    {
        get
        {
            // Portable mode: if a profiles.json sits next to the exe, use that folder.
            var exeDir = AppContext.BaseDirectory;
            if (File.Exists(Path.Combine(exeDir, "profiles.json"))) return exeDir;
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "RomeoPrint");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string FilePath => Path.Combine(DataDir, "profiles.json");

    public static ProfileFile Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<ProfileFile>(File.ReadAllText(FilePath), Json) ?? new ProfileFile();
        }
        catch (Exception ex)
        {
            MessageBox.Show("קובץ הפרופילים פגום, נטענים פרופילי ברירת מחדל.\n" + ex.Message, "Romeo Print");
            try { File.Copy(FilePath, FilePath + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")); } catch { }
        }
        var defaults = LoadDefaults();
        Save(defaults);
        return defaults;
    }

    public static ProfileFile LoadDefaults()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("default-profiles.json");
        if (s == null) return new ProfileFile();
        return JsonSerializer.Deserialize<ProfileFile>(s, Json) ?? new ProfileFile();
    }

    public static void Save(ProfileFile f)
    {
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(f, Json));
        if (File.Exists(FilePath))
        {
            try { File.Copy(FilePath, FilePath + ".bak", true); } catch { }
        }
        File.Move(tmp, FilePath, true);
    }

    public static void Export(ProfileFile f, string path) => File.WriteAllText(path, JsonSerializer.Serialize(f, Json));

    public static ProfileFile Import(string path) =>
        JsonSerializer.Deserialize<ProfileFile>(File.ReadAllText(path), Json) ?? throw new InvalidDataException("קובץ ריק");
}

public static class JobLog
{
    public static void Write(PrintProfile p, string file, int copies, int pages, string result)
    {
        try
        {
            var path = Path.Combine(ProfileStore.DataDir, "print-log.csv");
            bool header = !File.Exists(path);
            using var w = new StreamWriter(path, true, new System.Text.UTF8Encoding(true));
            if (header) w.WriteLine("time,user,profile,printer,file,copies,pages,result");
            string Q(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
            w.WriteLine(string.Join(",", Q(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")), Q(Environment.UserName),
                Q(p.Name), Q(p.PrinterName), Q(Path.GetFileName(file)), copies, pages, Q(result)));
        }
        catch { /* logging must never block printing */ }
    }
}
