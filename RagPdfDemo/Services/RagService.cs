using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace RagPdfDemo.Services;

public sealed class RagService
{
    private readonly ICosmosChunkRepository _repository;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<RagService> _logger;

    public RagService(
        ICosmosChunkRepository repository,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<RagService> logger)
    {
        _repository = repository;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<string> AnswerAsync(string question)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            return "La pregunta es obligatoria.";
        }

        var relevantDocuments = await _repository.GetTopBySimilarityAsync(question, 3);
        if (relevantDocuments.Count == 0)
        {
            return "No encontré contexto relevante en Cosmos DB. Verifica que la indexación del PDF se haya ejecutado.";
        }

        var relevantChunks = relevantDocuments
            .Select(doc => new PdfChunk(doc.chunkId, doc.text))
            .ToList();

        var prompt = BuildPrompt(question, relevantChunks);
        return await CallChatModelAsync(prompt);
    }

    private static string BuildPrompt(string question, List<PdfChunk> chunks)
    {
        var contextBuilder = new StringBuilder();
        foreach (var chunk in chunks)
        {
            contextBuilder.AppendLine($"[Chunk {chunk.Id}]");
            contextBuilder.AppendLine(chunk.Text);
            contextBuilder.AppendLine();
        }

        return
$"""
Eres un asistente técnico. Responde solo con información del contexto.
Si no hay información suficiente, dilo explícitamente.

Contexto:
{contextBuilder}

Pregunta:
{question}
""";
    }

    private async Task<string> CallChatModelAsync(string prompt)
    {
        var endpoint = _configuration["ChatModel:Endpoint"];
        var apiKey = _configuration["ChatModel:ApiKey"];
        var model = _configuration["ChatModel:Model"];

        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(model))
        {
            _logger.LogInformation("Configuración de modelo incompleta. Usando respuesta simulada.");
            return SimulatedResponse();
        }

        try
        {
            var client = _httpClientFactory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);

            if (IsAzureOpenAiEndpoint(endpoint))
            {
                request.Headers.Add("api-key", apiKey);
            }
            else
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }

            var payload = new
            {
                model,
                messages = new object[]
                {
                    new { role = "system", content = "Eres un asistente técnico útil y conciso." },
                    new { role = "user", content = prompt }
                },
                temperature = 0.2
            };

            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Error llamando al modelo: {StatusCode}", response.StatusCode);
                return SimulatedResponse();
            }

            var raw = await response.Content.ReadAsStringAsync();
            var content = TryParseAssistantMessage(raw);

            if (string.IsNullOrWhiteSpace(content))
            {
                _logger.LogWarning("Respuesta del modelo sin contenido parseable. Usando fallback.");
                return SimulatedResponse();
            }

            return content;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fallo llamando al modelo de chat. Usando respuesta simulada.");
            return SimulatedResponse();
        }
    }

    private static bool IsAzureOpenAiEndpoint(string endpoint)
    {
        return endpoint.Contains("openai.azure.com", StringComparison.OrdinalIgnoreCase);
    }

    private static string? TryParseAssistantMessage(string responseJson)
    {
        using var document = JsonDocument.Parse(responseJson);

        if (!document.RootElement.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
        {
            return null;
        }

        var firstChoice = choices[0];
        if (!firstChoice.TryGetProperty("message", out var message))
        {
            return null;
        }

        if (!message.TryGetProperty("content", out var content))
        {
            return null;
        }

        return content.GetString()?.Trim();
    }

    private static string SimulatedResponse()
    {
        return "Respuesta simulada (TODO: conectar modelo de chat). Se han usado los chunks más relevantes del PDF como contexto.";
    }
}
