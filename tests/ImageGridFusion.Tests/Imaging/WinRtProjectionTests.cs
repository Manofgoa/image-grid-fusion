using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using ImageGridFusion.Explorer;
using ImageGridFusion.Imaging;

namespace ImageGridFusion.Tests.Imaging;

/// <summary>
/// The app's own WinRT projection (ImageGridFusion.WinRT, RULES.md § WinRT Projection) reaches Windows at run time: a
/// PDF opened and rendered, an image read by Windows OCR. A namespace missing from the projection fails the build; one
/// projected wrong fails here. See workfiles/20261120-exe-size-and-memory.md § Test Impact.
/// </summary>
[TestClass]
public sealed class WinRtProjectionTests
{
    private string _folder = "";

    [TestInitialize]
    public void CreateFolder()
    {
        this._folder = Path.Combine(Path.GetTempPath(), "winrt-projection-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this._folder);
    }

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(this._folder, recursive: true);

    [TestMethod]
    public void APdfOpensAndRenders()
    {
        string path = Path.Combine(this._folder, "page.pdf");
        File.WriteAllBytes(path, OnePagePdf());

        using var pages = PdfPages.TryOpen(path);

        Assert.IsNotNull(pages);
        Assert.AreEqual(1, pages.Count);
        using var page = pages.Render(0);
        Assert.IsTrue(page.Width > 0 && page.Height > 0);
    }

    [TestMethod]
    public void WindowsOcrReadsAnImage()
    {
        string path = Path.Combine(this._folder, "text.png");
        using (var bitmap = new Bitmap(900, 220))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var font = new Font("Arial", 72, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            graphics.Clear(Color.White);
            graphics.DrawString("HELLO WORLD", font, Brushes.Black, 30, 60);
            bitmap.Save(path, ImageFormat.Png);
        }

        using var extractor = new ContentExtractor();
        if (!extractor.CanRecognize)
        {
            Assert.Inconclusive("No Windows OCR language installed on this machine.");
        }

        string text = string.Concat(extractor.Extract(path, ContentPass.Windows).Select(result => result.Text));

        StringAssert.Contains(text.ToUpperInvariant(), "HELLO");
    }

    // A one-page PDF, its cross-reference table at the right offsets.
    private static byte[] OnePagePdf()
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents 4 0 R /Resources << >> >>",
            "<< /Length 26 >>\nstream\n0 0 1 rg 20 20 160 60 re f\nendstream",
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets)
        {
            pdf.Append($"{offset:D10} 00000 n \n");
        }

        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
