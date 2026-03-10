using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;

namespace RagPdfDemo.Services;

public sealed record PdfChunk(int Id, string Text);

public sealed class PdfChunkService
{
    private const string RelativePdfPath = "Docs/guia_desarrollo_dotnet_real_madrid_tech.pdf";
    private const string SourceFileName = "guia_desarrollo_dotnet_real_madrid_tech.pdf";
    private readonly IWebHostEnvironment _environment;

    public PdfChunkService(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public List<PdfChunk> GetChunks(int wordsPerChunk = 300)
    {
        if (wordsPerChunk <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(wordsPerChunk));
        }

        var pdfPath = ResolvePdfPath();
        if (!File.Exists(pdfPath))
        {
            return [];
        }

        var text = ExtractText(pdfPath);
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var words = Regex.Split(text, @"\s+")
            .Where(word => !string.IsNullOrWhiteSpace(word))
            .ToArray();

        var chunks = new List<PdfChunk>();
        var chunkId = 1;

        for (var index = 0; index < words.Length; index += wordsPerChunk)
        {
            var chunkWords = words.Skip(index).Take(wordsPerChunk);
            var chunkText = string.Join(' ', chunkWords).Trim();

            if (!string.IsNullOrWhiteSpace(chunkText))
            {
                chunks.Add(new PdfChunk(chunkId, chunkText));
                chunkId++;
            }
        }

        return chunks;
    }

    public List<PdfChunk> FindRelevantChunks(string question, int topK = 3)
    {
        if (topK <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(topK));
        }

        if (string.IsNullOrWhiteSpace(question))
        {
            return [];
        }

        var questionTokens = Tokenize(question).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (questionTokens.Count == 0)
        {
            return [];
        }

        return GetChunks()
            .Select(chunk => new
            {
                Chunk = chunk,
                Score = CountOverlap(chunk.Text, questionTokens)
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Chunk.Id)
            .Take(topK)
            .Select(x => x.Chunk)
            .ToList();
    }

    public string GetSourceId()
    {
        return SourceFileName;
    }

    private static int CountOverlap(string text, HashSet<string> questionTokens)
    {
        var chunkTokens = Tokenize(text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (chunkTokens.Count == 0)
        {
            return 0;
        }

        return questionTokens.Count(chunkTokens.Contains);
    }

    private static IEnumerable<string> Tokenize(string text)
    {
        foreach (Match match in Regex.Matches(text.ToLowerInvariant(), @"\p{L}[\p{L}\p{Nd}_-]{1,}"))
        {
            yield return match.Value;
        }
    }

    private string ResolvePdfPath()
    {
        var preferredPath = Path.Combine(_environment.ContentRootPath, RelativePdfPath.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(preferredPath))
        {
            return preferredPath;
        }

        var fallbackPath = Path.Combine(_environment.ContentRootPath, "Docs", "guia_desarrollo_dotnet_real_madrid_tech.pdf");
        return fallbackPath;
    }

    private static string ExtractText(string pdfPath)
    {
        using var document = PdfDocument.Open(pdfPath);

        var builder = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            builder.AppendLine(page.Text);
        }

        return Regex.Replace(builder.ToString(), @"\s+", " ").Trim();
    }
}
