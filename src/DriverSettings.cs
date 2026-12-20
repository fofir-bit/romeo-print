using System.Drawing.Printing;
using System.Runtime.InteropServices;

namespace RomeoPrint;

/// <summary>
/// Opens the printer driver's own "Printing Preferences" dialog and captures the full
/// DEVMODE it returns (including the driver's private part: Epson media type, quality,
/// colour adjustments, mirror, borderless expansion, DNP colour settings...).
/// The captured bytes are replayed on every print, so the result is identical each time.
/// </summary>
public static class DriverSettings
{
    const int DM_OUT_BUFFER = 2, DM_IN_PROMPT = 4, DM_IN_BUFFER = 8;
    const int IDOK = 1;
    const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool OpenPrinter(string pPrinterName, out IntPtr phPrinter, IntPtr pDefault);

    [DllImport("winspool.drv", SetLastError = true)]
    static extern bool ClosePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern int DocumentProperties(IntPtr hwnd, IntPtr hPrinter, string pDeviceName,
        IntPtr pDevModeOutput, IntPtr pDevModeInput, int fMode);

    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr h);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr h);

    /// <summary>Shows the driver dialog. Returns the new DEVMODE (base64) or null when cancelled.</summary>
    public static string? Edit(IWin32Window owner, string printerName, string? currentDevMode)
    {
        if (!OpenPrinter(printerName, out var hPrinter, IntPtr.Zero))
            throw new InvalidOperationException($"לא ניתן לפתוח את המדפסת \"{printerName}\" (שגיאה {Marshal.GetLastWin32Error()}).");
        IntPtr outBuf = IntPtr.Zero, inBuf = IntPtr.Zero;
        try
        {
            int size = DocumentProperties(owner.Handle, hPrinter, printerName, IntPtr.Zero, IntPtr.Zero, 0);
            if (size <= 0) throw new InvalidOperationException("הדרייבר לא החזיר הגדרות.");
            outBuf = Marshal.AllocHGlobal(size);
            int mode = DM_IN_PROMPT | DM_OUT_BUFFER;

            byte[]? saved = Decode(currentDevMode);
            if (saved != null)
            {
                // Make sure the input buffer is at least as large as the driver expects.
                inBuf = Marshal.AllocHGlobal(Math.Max(size, saved.Length));
                Marshal.Copy(new byte[Math.Max(size, saved.Length)], 0, inBuf, Math.Max(size, saved.Length));
                Marshal.Copy(saved, 0, inBuf, saved.Length);
                mode |= DM_IN_BUFFER;
            }

            int r = DocumentProperties(owner.Handle, hPrinter, printerName, outBuf, inBuf, mode);
            if (r != IDOK) return null;
            var bytes = new byte[size];
            Marshal.Copy(outBuf, bytes, 0, size);
            return Convert.ToBase64String(bytes);
        }
        finally
        {
            if (outBuf != IntPtr.Zero) Marshal.FreeHGlobal(outBuf);
            if (inBuf != IntPtr.Zero) Marshal.FreeHGlobal(inBuf);
            ClosePrinter(hPrinter);
        }
    }

    /// <summary>Builds PrinterSettings/PageSettings carrying the saved DEVMODE.</summary>
    public static PrinterSettings Apply(string printerName, string devModeB64)
    {
        var ps = new PrinterSettings { PrinterName = printerName };
        if (!ps.IsValid) throw new InvalidOperationException($"המדפסת \"{printerName}\" לא מותקנת במחשב הזה.");
        var bytes = Decode(devModeB64) ?? throw new InvalidOperationException("לפרופיל אין הגדרות דרייבר שמורות.");
        IntPtr h = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes.Length);
        try
        {
            IntPtr p = GlobalLock(h);
            Marshal.Copy(bytes, 0, p, bytes.Length);
            GlobalUnlock(h);
            ps.SetHdevmode(h);
            ps.DefaultPageSettings.SetHdevmode(h);
        }
        finally { GlobalFree(h); }
        return ps;
    }

    /// <summary>Short human summary read back from the saved settings.</summary>
    public static string Describe(string printerName, string? devModeB64)
    {
        if (string.IsNullOrEmpty(devModeB64)) return "לא הוגדר עדיין";
        try
        {
            var ps = Apply(printerName, devModeB64);
            var pg = ps.DefaultPageSettings;
            double wmm = pg.PaperSize.Width * 0.254, hmm = pg.PaperSize.Height * 0.254;
            if (pg.Landscape) (wmm, hmm) = (hmm, wmm);
            return $"נייר: {pg.PaperSize.PaperName} ({wmm:0}×{hmm:0} מ\"מ), {(pg.Landscape ? "לרוחב" : "לאורך")}, " +
                   $"שוליים קשיחים: {pg.HardMarginX * 0.254:0.#}/{pg.HardMarginY * 0.254:0.#} מ\"מ";
        }
        catch (Exception ex) { return "שגיאה: " + ex.Message; }
    }

    static byte[]? Decode(string? b64)
    {
        if (string.IsNullOrEmpty(b64)) return null;
        try { return Convert.FromBase64String(b64); } catch { return null; }
    }
}
