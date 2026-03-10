using RagPdfDemo.Services;
using Microsoft.Azure.Cosmos;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHttpClient();
var cosmosOptions = new CosmosOptions();
builder.Configuration.GetSection("CosmosDb").Bind(cosmosOptions);
builder.Services.AddSingleton(cosmosOptions);
builder.Services.AddSingleton(_ =>
{
    if (!string.IsNullOrWhiteSpace(cosmosOptions.ConnectionString))
    {
        return new CosmosClient(cosmosOptions.ConnectionString);
    }

    return new CosmosClient(cosmosOptions.Endpoint, cosmosOptions.Key);
});
builder.Services.AddSingleton<ITextEmbeddingService, TextEmbeddingService>();
builder.Services.AddSingleton<ICosmosChunkRepository, CosmosChunkRepository>();
builder.Services.AddHostedService<PdfIndexingHostedService>();
builder.Services.AddSingleton<PdfChunkService>();
builder.Services.AddSingleton<RagService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapPost("/api/rag", async (RagRequest request, RagService ragService) =>
{
    if (string.IsNullOrWhiteSpace(request.Question))
    {
        return Results.BadRequest("The 'question' field is required.");
    }

    var answer = await ragService.AnswerAsync(request.Question);
    var response = new RagResponse(answer);
    return Results.Ok(response);
})
.WithName("AskRag")
.WithOpenApi();

app.Run();

record RagRequest(string Question);

record RagResponse(string Answer);
