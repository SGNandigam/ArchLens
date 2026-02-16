using System.Text.Json;
using System.Text.Json.Serialization;
using ArchLens.Application.Interfaces;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Generators;

/// <summary>
/// Generates architecture-model.json output with full analysis results.
/// Uses System.Text.Json with camelCase naming and indented formatting.
/// </summary>
public sealed class JsonReportGenerator : IReportGenerator
{
    private readonly ILogger<JsonReportGenerator> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public JsonReportGenerator(ILogger<JsonReportGenerator> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string Format => "json";

    public async Task GenerateAsync(AnalysisResult result, string outputDirectory, CancellationToken cancellationToken = default)
    {
        var filePath = Path.Combine(outputDirectory, "architecture-model.json");
        _logger.LogInformation("Generating JSON report: {Path}", filePath);

        var json = JsonSerializer.Serialize(result, JsonOptions);
        await File.WriteAllTextAsync(filePath, json, cancellationToken);

        _logger.LogInformation("JSON report generated: {Size:N0} bytes", new FileInfo(filePath).Length);
    }
}
