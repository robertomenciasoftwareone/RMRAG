using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;

namespace RagPdfDemo.Services;

public interface IRagService
{
    Task<string> AskAsync(string question, CancellationToken cancellationToken = default);
}

public sealed class SimplePdfRagService : IRagService
{
    private readonly Lazy<List<string>> _chunks;
    private readonly string _pdfPath;

    public SimplePdfRagService(IWebHostEnvironment environment)
    {
        var docsPath = Path.Combine(environment.ContentRootPath, "Docs");
        var firstPdf = Directory.Exists(docsPath)
            ? Directory.GetFiles(docsPath, "*.pdf", SearchOption.TopDirectoryOnly).FirstOrDefault()
            : null;

        _pdfPath = firstPdf ?? string.Empty;
        _chunks = new Lazy<List<string>>(LoadChunks);
    }

    public Task<string> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_pdfPath) || !File.Exists(_pdfPath))
        {
            return Task.FromResult("No se encontró ningún PDF en la carpeta Docs.");
        }

        var chunks = _chunks.Value;
        if (chunks.Count == 0)
        {
            return Task.FromResult("No se pudo extraer texto del PDF.");
        }

        var questionTokens = Tokenize(question).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (questionTokens.Count == 0)
        {
            return Task.FromResult("La pregunta no contiene términos válidos.");
        }

        var bestChunk = chunks
            .Select(chunk => new
            {
                Chunk = chunk,
                Score = ScoreChunk(chunk, questionTokens)
            })
            .OrderByDescending(x => x.Score)
            .FirstOrDefault();

        if (bestChunk is null || bestChunk.Score <= 0)
        {
            return Task.FromResult("No encontré información relevante en el PDF para responder esa pregunta.");
        }

        var compactChunk = Compact(bestChunk.Chunk, 700);
        var answer = $"Según la guía: {compactChunk}";

        return Task.FromResult(answer);
    }

    private List<string> LoadChunks()
    {
        using var document = PdfDocument.Open(_pdfPath);

        var fullText = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            fullText.AppendLine(page.Text);
        }

        var normalized = Regex.Replace(fullText.ToString(), @"\s+", " ").Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return [];
        }

        var sentences = Regex.Split(normalized, @"(?<=[\.!?])\s+")
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        var chunks = new List<string>();
        var current = new StringBuilder();

        foreach (var sentence in sentences)
        {
            if (current.Length + sentence.Length > 900)
            {
                chunks.Add(current.ToString().Trim());
                current.Clear();
            }

            current.Append(sentence).Append(' ');
        }

        if (current.Length > 0)
        {
            chunks.Add(current.ToString().Trim());
        }

        return chunks;
    }

    private static int ScoreChunk(string chunk, HashSet<string> questionTokens)
    {
        var chunkTokens = Tokenize(chunk).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (chunkTokens.Count == 0)
        {
            return 0;
        }

        var overlap = questionTokens.Count(chunkTokens.Contains);
        return overlap;
    }

    private static IEnumerable<string> Tokenize(string text)
    {
        foreach (Match match in Regex.Matches(text.ToLowerInvariant(), @"\p{L}[\p{L}\p{Nd}_-]{1,}"))
        {
            yield return match.Value;
        }
    }

    private static string Compact(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        return text[..maxLength].TrimEnd() + "...";
    }
}
