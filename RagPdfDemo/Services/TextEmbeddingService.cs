using System.Text.RegularExpressions;

namespace RagPdfDemo.Services;

public interface ITextEmbeddingService
{
    float[] Embed(string text);
}

public sealed class TextEmbeddingService : ITextEmbeddingService
{
    private readonly int _vectorSize;

    public TextEmbeddingService(CosmosOptions options)
    {
        _vectorSize = options.VectorSize <= 0 ? 128 : options.VectorSize;
    }

    public float[] Embed(string text)
    {
        var vector = new float[_vectorSize];
        var tokens = Regex.Matches(text.ToLowerInvariant(), @"\p{L}[\p{L}\p{Nd}_-]{1,}")
            .Select(match => match.Value);

        foreach (var token in tokens)
        {
            var index = Math.Abs(token.GetHashCode()) % _vectorSize;
            vector[index] += 1;
        }

        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        if (norm <= 0)
        {
            return vector;
        }

        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] /= norm;
        }

        return vector;
    }
}
