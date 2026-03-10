namespace RagPdfDemo.Services;

public sealed class CosmosOptions
{
    public string ConnectionString { get; set; } = string.Empty;
    public string Endpoint { get; set; } = "https://localhost:8081";
    public string Key { get; set; } = "C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEhLMmWwWCGnrc=";
    public string DatabaseId { get; set; } = "RagPdfDemoDb";
    public string ContainerId { get; set; } = "PdfChunks";
    public bool InitializeOnStartup { get; set; } = true;
    public int VectorSize { get; set; } = 128;
}
