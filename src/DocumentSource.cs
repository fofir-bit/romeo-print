using System.Drawing;
using System.Drawing.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace RomeoPrint;

/// <summary>A file to print: an image (PNG/JPG/...) or a PDF (one or more pages).</summary>
public sealed class DocumentSource : IDisposable
{
    public static readonly string[] Extensions = { ".pdf", ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff", ".webp" };

    public string Path { get; }
    public int PageCount { get; }
    readonly PdfDocument? _pdf;
    readonly Bitmap? _image;

    DocumentSource(string path, PdfDocument? pdf, Bitmap? image, int pages)
    {
        Path = path; _pdf = pdf; _image = image; PageCount = pages;
    }

    public static bool IsSupported(string path) =>
        Extensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    public static DocumentSource Open(string path)
    {
        if (System.IO.Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            var pdf = Task.Run(async () =>
            {
                var f = await StorageFile.GetFileFromPathAsync(System.IO.Path.GetFullPath(path));
                return await PdfDocument.LoadFromFileAsync(f);
            }).GetAwaiter().GetResult();
            return new DocumentSource(path, pdf, null, (int)pdf.PageCount);
        }
        // Load into memory so the file is not locked while open.
        using var fs = File.OpenRead(path);
        using var tmp = new Bitmap(fs);
        var bmp = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format24bppRgb);
        bmp.SetResolution(tmp.HorizontalResolution, tmp.VerticalResolution);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White); // flatten transparency on white, like a print would
            g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height);
        }
        return new DocumentSource(path, null, bmp, 1);
    }

    /// <summary>Page size in millimetres (for images: from their DPI, if any).</summary>
    public SizeF PageSizeMm(int index)
    {
        if (_pdf != null)
        {
            var s = _pdf.GetPage((uint)index).Size; // DIPs = 1/96 inch
            return new SizeF((float)(s.Width / 96 * 25.4), (float)(s.Height / 96 * 25.4));
        }
        var dpiX = _image!.HorizontalResolution > 1 ? _image.HorizontalResolution : 96;
        var dpiY = _image.VerticalResolution > 1 ? _image.VerticalResolution : 96;
        return new SizeF(_image.Width / dpiX * 25.4f, _image.Height / dpiY * 25.4f);
    }

    /// <summary>Aspect ratio width/height of a page.</summary>
    public double Aspect(int index)
    {
        if (_image != null) return (double)_image.Width / _image.Height;
        var s = PageSizeMm(index);
        return s.Width / s.Height;
    }

    /// <summary>
    /// Renders a page. For a PDF, pixel size is chosen from the physical size on paper and dpi,
    /// so the printer receives full resolution. Images are returned as they are.
    /// </summary>
    public Bitmap Render(int index, SizeF targetMm, int dpi)
    {
        if (_image != null) return (Bitmap)_image.Clone();
        double pxW = targetMm.Width / 25.4 * dpi, pxH = targetMm.Height / 25.4 * dpi;
        const double maxSide = 7200; // keep memory sane (A4 at ~600 dpi)
        double k = Math.Min(1, maxSide / Math.Max(pxW, pxH));
        return RenderPdfPx(index, pxW * k, pxH * k);
    }

    Bitmap RenderPdfPx(int index, double pxW, double pxH)
    {
        var page = _pdf!.GetPage((uint)index);
        return Task.Run(async () =>
        {
            using var stream = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(stream, new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Max(1, Math.Round(pxW)),
                DestinationHeight = (uint)Math.Max(1, Math.Round(pxH)),
                BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255),
            });
            stream.Seek(0);
            using var net = stream.AsStream();
            using var tmp = new Bitmap(net);
            return new Bitmap(tmp);
        }).GetAwaiter().GetResult();
    }

    /// <summary>Small preview of the first page.</summary>
    public Bitmap Preview(int maxPx)
    {
        if (_image != null)
        {
            double k = Math.Min(1.0, (double)maxPx / Math.Max(_image.Width, _image.Height));
            return new Bitmap(_image, Math.Max(1, (int)(_image.Width * k)), Math.Max(1, (int)(_image.Height * k)));
        }
        var s = PageSizeMm(0);
        double kk = maxPx / Math.Max(s.Width, s.Height);
        return RenderPdfPx(0, s.Width * kk, s.Height * kk);
    }

    public void Dispose() => _image?.Dispose();
}
