using Microsoft.Azure.Cosmos;

namespace RagPdfDemo.Services;

public interface ICosmosChunkRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<bool> HasSourceAsync(string sourceId, CancellationToken cancellationToken = default);
    Task UpsertChunksAsync(string sourceId, IEnumerable<PdfChunk> chunks, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PdfChunkVectorDocument>> GetTopBySimilarityAsync(string question, int topK, CancellationToken cancellationToken = default);
}

public sealed class CosmosChunkRepository : ICosmosChunkRepository
{
    private readonly CosmosClient _client;
    private readonly CosmosOptions _options;
    private readonly ITextEmbeddingService _embeddingService;
    private Container? _container;

    public CosmosChunkRepository(CosmosClient client, CosmosOptions options, ITextEmbeddingService embeddingService)
    {
        _client = client;
        _options = options;
        _embeddingService = embeddingService;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var database = await _client.CreateDatabaseIfNotExistsAsync(_options.DatabaseId, cancellationToken: cancellationToken);
        var containerResponse = await database.Database.CreateContainerIfNotExistsAsync(
            id: _options.ContainerId,
            partitionKeyPath: "/sourceId",
            cancellationToken: cancellationToken);

        _container = containerResponse.Container;
    }

    public async Task<bool> HasSourceAsync(string sourceId, CancellationToken cancellationToken = default)
    {
        var container = await GetContainerAsync(cancellationToken);

        var query = new QueryDefinition("SELECT TOP 1 c.id FROM c WHERE c.sourceId = @sourceId")
            .WithParameter("@sourceId", sourceId);

        using var iterator = container.GetItemQueryIterator<PdfChunkVectorDocument>(
            query,
            requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(sourceId) });

        if (!iterator.HasMoreResults)
        {
            return false;
        }

        var page = await iterator.ReadNextAsync(cancellationToken);
        return page.Count > 0;
    }

    public async Task UpsertChunksAsync(string sourceId, IEnumerable<PdfChunk> chunks, CancellationToken cancellationToken = default)
    {
        var container = await GetContainerAsync(cancellationToken);

        foreach (var chunk in chunks)
        {
            var document = new PdfChunkVectorDocument
            {
                id = $"{sourceId}-{chunk.Id}",
                sourceId = sourceId,
                chunkId = chunk.Id,
                text = chunk.Text,
                vector = _embeddingService.Embed(chunk.Text),
                createdAt = DateTimeOffset.UtcNow
            };

            await container.UpsertItemAsync(document, new PartitionKey(document.sourceId), cancellationToken: cancellationToken);
        }
    }

    public async Task<IReadOnlyList<PdfChunkVectorDocument>> GetTopBySimilarityAsync(string question, int topK, CancellationToken cancellationToken = default)
    {
        var container = await GetContainerAsync(cancellationToken);
        var questionVector = _embeddingService.Embed(question);

        var query = new QueryDefinition("SELECT c.id, c.sourceId, c.chunkId, c.text, c.vector, c.createdAt FROM c");
        using var iterator = container.GetItemQueryIterator<PdfChunkVectorDocument>(query);

        var all = new List<PdfChunkVectorDocument>();
        while (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(cancellationToken);
            all.AddRange(page);
        }

        return all
            .Select(item => new
            {
                Item = item,
                Score = CosineSimilarity(questionVector, item.vector)
            })
            .OrderByDescending(x => x.Score)
            .Take(Math.Max(1, topK))
            .Select(x => x.Item)
            .ToList();
    }

    private async Task<Container> GetContainerAsync(CancellationToken cancellationToken)
    {
        if (_container is not null)
        {
            return _container;
        }

        await InitializeAsync(cancellationToken);
        return _container!;
    }

    private static float CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length == 0 || b.Length == 0 || a.Length != b.Length)
        {
            return 0;
        }

        var dot = 0f;
        var normA = 0f;
        var normB = 0f;

        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        if (normA <= 0 || normB <= 0)
        {
            return 0;
        }

        return dot / (MathF.Sqrt(normA) * MathF.Sqrt(normB));
    }
}
