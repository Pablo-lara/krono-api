using System.Text;
using UglyToad.PdfPig;

namespace Krono.Api.Services;

public sealed class PdfExtractorService
{
    private const int MaxCharacters = 15000;

    public string ExtractText(Stream pdfStream)
    {
        var sb = new StringBuilder();

        using var document = PdfDocument.Open(pdfStream);
        foreach (var page in document.GetPages())
        {
            sb.AppendLine(page.Text);
            if (sb.Length >= MaxCharacters)
                break;
        }

        var text = sb.ToString().Trim();
        return text.Length > MaxCharacters ? text[..MaxCharacters] : text;
    }
}