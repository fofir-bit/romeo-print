using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;

namespace RomeoPrint;

public static class PrintEngine
{
    const int RenderDpi = 600;

    /// <summary>Prints the document with the profile's saved driver settings. Returns pages sent.</summary>
    public static int Print(PrintProfile profile, DocumentSource doc, int copies)
    {
        if (!profile.IsReady) throw new InvalidOperationException("הפרופיל עוד לא הוגדר (חסרה מדפסת או הגדרות דרייבר).");
        copies = Math.Clamp(copies, 1, 999);

        var ps = DriverSettings.Apply(profile.PrinterName, profile.DevMode!);
        ps.Copies = 1; // we send each copy as its own page: every driver respects that
        using var pd = new PrintDocument
        {
            PrinterSettings = ps,
            DefaultPageSettings = (PageSettings)ps.DefaultPageSettings.Clone(),
            DocumentName = "Romeo - " + System.IO.Path.GetFileName(doc.Path),
            PrintController = new StandardPrintController(),
            OriginAtMargins = false,
        };

        int total = doc.PageCount * copies, sent = 0;
        bool cacheAll = doc.PageCount <= 3;
        var cache = new Dictionary<int, Bitmap>();

        pd.PrintPage += (_, e) =>
        {
            int pageIndex = sent % doc.PageCount; // collated: 1,2,3,1,2,3...
            var g = e.Graphics!;
            g.PageUnit = GraphicsUnit.Display; // 1/100 inch
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;

            // Full sheet in the graphics coordinates (origin = printable-area corner).
            var paper = new RectangleF(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY,
                                       e.PageBounds.Width, e.PageBounds.Height);
            bool paperLandscape = paper.Width > paper.Height;
            bool fileLandscape = doc.Aspect(pageIndex) > 1.0;
            bool rotate = profile.AutoRotate && Math.Abs(doc.Aspect(pageIndex) - 1.0) > 0.02 && paperLandscape != fileLandscape;

            if (!cache.TryGetValue(pageIndex, out var bmp))
            {
                var paperMm = new SizeF(paper.Width * 0.254f, paper.Height * 0.254f);
                var renderMm = profile.Fit == FitMode.ActualSize ? doc.PageSizeMm(pageIndex)
                    : rotate ? new SizeF(paperMm.Height, paperMm.Width) : paperMm;
                bmp = doc.Render(pageIndex, renderMm, RenderDpi);
                if (rotate) bmp.RotateFlip(RotateFlipType.Rotate90FlipNone);
                if (profile.MirrorInApp) bmp.RotateFlip(RotateFlipType.RotateNoneFlipX);
                if (cacheAll) cache[pageIndex] = bmp;
            }

            RectangleF dest;
            if (profile.Fit == FitMode.ActualSize)
            {
                var mm = doc.PageSizeMm(pageIndex);
                float w = mm.Width / 0.254f, h = mm.Height / 0.254f; // hundredths of an inch
                if (rotate) (w, h) = (h, w);
                dest = new RectangleF(paper.X + (paper.Width - w) / 2, paper.Y + (paper.Height - h) / 2, w, h);
            }
            else dest = Place(bmp.Size, paper, profile.Fit);
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY); // no grey edge line from bicubic sampling
                g.DrawImage(bmp, Rectangle.Round(dest), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
            }
            if (!cacheAll) bmp.Dispose();

            sent++;
            e.HasMorePages = sent < total;
        };

        try { pd.Print(); }
        finally { foreach (var b in cache.Values) b.Dispose(); }
        return sent;
    }

    static RectangleF Place(Size img, RectangleF paper, FitMode fit)
    {
        if (fit == FitMode.FillPaper) return paper;
        double sx = paper.Width / img.Width, sy = paper.Height / img.Height;
        double s = fit == FitMode.FitInside ? Math.Min(sx, sy) : Math.Max(sx, sy);
        float w = (float)(img.Width * s), h = (float)(img.Height * s);
        return new RectangleF(paper.X + (paper.Width - w) / 2, paper.Y + (paper.Height - h) / 2, w, h);
    }

    /// <summary>Warns when the file proportions do not match the paper (wrong Canva size, wrong profile).</summary>
    public static string? CheckFit(PrintProfile profile, DocumentSource doc)
    {
        try
        {
            if (!profile.IsReady) return null;
            var ps = DriverSettings.Apply(profile.PrinterName, profile.DevMode!);
            var pg = ps.DefaultPageSettings;
            double pw = pg.PaperSize.Width, ph = pg.PaperSize.Height;
            if (pg.Landscape) (pw, ph) = (ph, pw);
            if (profile.Fit == FitMode.ActualSize)
            {
                var m = doc.PageSizeMm(0);
                double fw = m.Width, fh = m.Height, pwm = pw * 0.254, phm = ph * 0.254;
                if (profile.AutoRotate && (fw > fh) != (pwm > phm)) (fw, fh) = (fh, fw);
                return fw > pwm + 1 || fh > phm + 1
                    ? $"שימו לב: הקובץ ({m.Width:0}×{m.Height:0} מ\"מ) גדול מהנייר ({pwm:0}×{phm:0} מ\"מ) ויחתך."
                    : null;
            }
            double paperAspect = pw / ph, fileAspect = doc.Aspect(0);
            if (profile.AutoRotate && (paperAspect > 1) != (fileAspect > 1)) fileAspect = 1 / fileAspect;
            double diff = Math.Abs(fileAspect - paperAspect) / paperAspect;
            if (diff > 0.03)
            {
                var f = doc.PageSizeMm(0);
                return $"שימו לב: היחס של הקובץ ({f.Width:0}×{f.Height:0} מ\"מ) לא תואם לנייר של הפרופיל " +
                       $"({pw * 0.254:0}×{ph * 0.254:0} מ\"מ). ייתכן שנבחר פרופיל לא נכון.";
            }
        }
        catch { }
        return null;
    }
}
