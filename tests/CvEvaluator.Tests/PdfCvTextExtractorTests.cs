using CvEvaluator.Services;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace CvEvaluator.Tests;

public class PdfCvTextExtractorTests
{
    private readonly PdfCvTextExtractor _extractor = new();

    [Fact]
    public void ExtractText_ExtractsReadableTextFromValidPdf()
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(PageSize.A4);
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        page.AddText("Jane Doe - Senior .NET Engineer", 14, new PdfPoint(40, 780), font);
        page.AddText("Skills: C#, .NET 10, Blazor, Azure", 11, new PdfPoint(40, 750), font);
        var bytes = builder.Build();

        using var ms = new MemoryStream(bytes);
        var text = _extractor.ExtractText(ms, "jane-doe-cv.pdf");

        Assert.Contains("Jane Doe", text);
        Assert.Contains("Blazor", text);
    }

    [Fact]
    public void ExtractText_ThrowsForNonPdfExtension()
    {
        using var ms = new MemoryStream("hello"u8.ToArray());

        var ex = Assert.Throws<InvalidOperationException>(() => _extractor.ExtractText(ms, "resume.docx"));
        Assert.Contains("PDF", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExtractText_ThrowsForEmptyStream()
    {
        using var ms = new MemoryStream();

        Assert.Throws<InvalidOperationException>(() => _extractor.ExtractText(ms, "empty.pdf"));
    }
}
