using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RomeoPrint;

/// <summary>
/// Self-update. On start the app reads a small manifest over HTTPS. When it names a newer
/// version, the person is asked; the new exe is downloaded, its SHA-256 is checked, and the
/// manifest's ECDSA signature is verified with the public key built into this exe. Only a file
/// signed with Romeo's private key can be installed. The previous exe is kept for rollback.
/// </summary>
public static class Updater
{
    public const string ManifestUrl = "https://raw.githubusercontent.com/fofir-bit/romeo-print/main/update/latest.json";

    const string PublicKeyPem = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEeInK1hrGOJ9TqNUBJWI9FOe7VsT9
        WNo3VObdRzt9lNTM+l9PzLXiWC0WYb9Xul2fbhbW6e7DLwUcv5uyCEAamA==
        -----END PUBLIC KEY-----
        """;

    public sealed class Manifest
    {
        public string Version { get; set; } = "";
        public string Url { get; set; } = "";
        public string Sha256 { get; set; } = "";
        public string Notes { get; set; } = "";
        public string Signature { get; set; } = "";
    }

    public static Version Current => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "RomeoPrint.exe");
    public static string OldExePath => Path.Combine(Path.GetDirectoryName(ExePath)!, "RomeoPrint.previous.exe");

    static HttpClient NewClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("RomeoPrint/" + Current);
        return c;
    }

    /// <summary>Returns a verified manifest newer than this version, or null.</summary>
    public static async Task<Manifest?> CheckAsync()
    {
        using var http = NewClient();
        var json = await http.GetStringAsync(ManifestUrl + "?t=" + DateTime.UtcNow.Ticks);
        var m = JsonSerializer.Deserialize<Manifest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (m == null || !System.Version.TryParse(m.Version, out var v)) return null;
        if (v <= Current) return null;
        if (!VerifySignature(m)) throw new InvalidDataException("העדכון לא חתום כראוי ולכן נחסם.");
        if (!m.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("כתובת העדכון לא מאובטחת.");
        return m;
    }

    static bool VerifySignature(Manifest m)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(PublicKeyPem);
            var data = Encoding.UTF8.GetBytes($"{m.Version}\n{m.Sha256.ToLowerInvariant()}\n{m.Url}");
            return ecdsa.VerifyData(data, Convert.FromBase64String(m.Signature), HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence);
        }
        catch { return false; }
    }

    /// <summary>Downloads, verifies, swaps the exe and restarts. Throws on any problem; the old exe stays.</summary>
    public static async Task InstallAsync(Manifest m, IProgress<int>? progress)
    {
        var dir = Path.GetDirectoryName(ExePath)!;
        var tmp = Path.Combine(dir, "RomeoPrint.download");
        using (var http = NewClient())
        using (var resp = await http.GetAsync(m.Url, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? 0;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(tmp);
            var buf = new byte[1 << 16];
            long got = 0; int n;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                got += n;
                if (total > 0) progress?.Report((int)(got * 100 / total));
            }
        }

        string hash;
        await using (var f = File.OpenRead(tmp)) hash = Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant();
        if (hash != m.Sha256.ToLowerInvariant())
        {
            File.Delete(tmp);
            throw new InvalidDataException("הקובץ שהורד לא תואם לחתימה. העדכון בוטל.");
        }

        // A running exe can be renamed on Windows, not overwritten.
        if (File.Exists(OldExePath)) File.Delete(OldExePath);
        File.Move(ExePath, OldExePath);
        try { File.Move(tmp, ExePath); }
        catch { File.Move(OldExePath, ExePath); throw; }

        Process.Start(new ProcessStartInfo(ExePath) { UseShellExecute = true });
        Application.Exit();
    }

    public static bool CanRollback => File.Exists(OldExePath);

    /// <summary>Swaps back to the previous exe and restarts.</summary>
    public static void Rollback()
    {
        var cur = ExePath;
        var swap = cur + ".swap";
        if (File.Exists(swap)) File.Delete(swap);
        File.Move(cur, swap);
        File.Move(OldExePath, cur);
        File.Move(swap, OldExePath);
        Process.Start(new ProcessStartInfo(cur) { UseShellExecute = true });
        Application.Exit();
    }

    /// <summary>Removes the leftover download after a restart.</summary>
    public static void Cleanup()
    {
        try { File.Delete(Path.Combine(Path.GetDirectoryName(ExePath)!, "RomeoPrint.download")); } catch { }
    }
}
