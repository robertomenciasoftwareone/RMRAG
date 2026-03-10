namespace RagPdfDemo.Services;

public sealed class PdfIndexingHostedService : IHostedService
{
    private readonly PdfChunkService _pdfChunkService;
    private readonly ICosmosChunkRepository _repository;
    private readonly CosmosOptions _options;
    private readonly ILogger<PdfIndexingHostedService> _logger;

    public PdfIndexingHostedService(
        PdfChunkService pdfChunkService,
        ICosmosChunkRepository repository,
        CosmosOptions options,
        ILogger<PdfIndexingHostedService> logger)
    {
        _pdfChunkService = pdfChunkService;
        _repository = repository;
        _options = options;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_options.InitializeOnStartup)
        {
            _logger.LogInformation("Inicialización de índice PDF deshabilitada por configuración.");
            return;
        }

        try
        {
            await _repository.InitializeAsync(cancellationToken);

            var sourceId = _pdfChunkService.GetSourceId();
            var alreadyIndexed = await _repository.HasSourceAsync(sourceId, cancellationToken);
            if (alreadyIndexed)
            {
                _logger.LogInformation("El PDF ya estaba indexado en Cosmos DB: {SourceId}", sourceId);
                return;
            }

            var chunks = _pdfChunkService.GetChunks();
            if (chunks.Count == 0)
            {
                _logger.LogWarning("No se encontraron chunks para indexar desde el PDF.");
                return;
            }

            await _repository.UpsertChunksAsync(sourceId, chunks, cancellationToken);
            _logger.LogInformation("Indexación completada en Cosmos DB. Chunks: {Count}", chunks.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error indexando PDF en Cosmos DB al arrancar.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
