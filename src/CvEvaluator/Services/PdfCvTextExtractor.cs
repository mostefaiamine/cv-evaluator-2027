using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Content;

namespace CvEvaluator.Services;

public interface IPdfCvTextExtractor
{
    string ExtractText(Stream pdfStream, string fileName);
}

public sealed class PdfCvTextExtractor : IPdfCvTextExtractor
{
    public string ExtractText(Stream pdfStream, string fileName)
    {
        ArgumentNullException.ThrowIfNull(pdfStream);

        if (!fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Only PDF (.pdf) files are supported.");
        }

        using var memoryStream = new MemoryStream();
        pdfStream.CopyTo(memoryStream);
        memoryStream.Position = 0;

        if (memoryStream.Length == 0)
        {
            throw new InvalidOperationException("The uploaded PDF file is empty.");
        }

        try
        {
            using var document = PdfDocument.Open(memoryStream);
            var sb = new StringBuilder();
            var extractedUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var page in document.GetPages())
            {
                var pageText = ExtractPageLines(page);
                if (!string.IsNullOrWhiteSpace(pageText))
                {
                    sb.AppendLine(pageText);
                    sb.AppendLine();
                }

                // Extract embedded URI link annotations so clickable certification links are preserved
                foreach (var annotation in page.ExperimentalAccess.GetAnnotations())
                {
                    if (annotation.Action is UriAction uriAction && !string.IsNullOrWhiteSpace(uriAction.Uri))
                    {
                        extractedUrls.Add(uriAction.Uri.Trim());
                    }
                }
            }

            var content = sb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(content))
            {
                throw new InvalidOperationException(
                    "No selectable text could be extracted from this PDF. Please upload a text-based PDF (not a scanned image).");
            }

            if (extractedUrls.Count > 0)
            {
                sb.AppendLine("--- Embedded Hyperlinks Found in PDF ---");
                foreach (var url in extractedUrls)
                {
                    sb.AppendLine(url);
                }
            }

            return sb.ToString().Trim();
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to read PDF file '{fileName}': {ex.Message}", ex);
        }
    }

    private static string ExtractPageLines(Page page)
    {
        var words = page.GetWords().ToList();
        if (words.Count == 0)
        {
            return page.Text?.Trim() ?? string.Empty;
        }

        // Group words into horizontal lines using baseline Y (top-to-bottom), then sort left-to-right.
        const double lineTolerance = 3.0;
        var lines = new List<(double BaselineY, List<Word> Words)>();

        foreach (var word in words.OrderByDescending(w => w.BoundingBox.Bottom).ThenBy(w => w.BoundingBox.Left))
        {
            var y = word.BoundingBox.Bottom;
            var existingLine = lines.FirstOrDefault(l => Math.Abs(l.BaselineY - y) <= lineTolerance);
            if (existingLine.Words is not null)
            {
                existingLine.Words.Add(word);
            }
            else
            {
                lines.Add((y, [word]));
            }
        }

        var sb = new StringBuilder();
        foreach (var line in lines.OrderByDescending(l => l.BaselineY))
        {
            var lineText = string.Join(" ", line.Words.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text));
            if (!string.IsNullOrWhiteSpace(lineText))
            {
                sb.AppendLine(lineText);
            }
        }

        return sb.ToString().Trim();
    }
}
