namespace RagPdfDemo.Services;

public sealed class PdfChunkVectorDocument
{
    public string id { get; set; } = string.Empty;
    public string sourceId { get; set; } = string.Empty;
    public int chunkId { get; set; }
    public string text { get; set; } = string.Empty;
    public float[] vector { get; set; } = [];
    public DateTimeOffset createdAt { get; set; }
}
