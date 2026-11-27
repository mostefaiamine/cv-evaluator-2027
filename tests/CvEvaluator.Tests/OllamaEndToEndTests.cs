using CvEvaluator.Configuration;
using CvEvaluator.Models;
using CvEvaluator.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CvEvaluator.Tests;

public class OllamaEndToEndTests
{
    [Fact]
    public async Task EvaluateAsync_WithLocalOllamaGemma4_VerifiesCertificationsAndReturnsStructuredJson()
    {
        if (Environment.GetEnvironmentVariable("RUN_OLLAMA_E2E") != "1")
        {
            return;
        }

        var pdfPath = Environment.GetEnvironmentVariable("E2E_PDF_PATH");
        Assert.False(string.IsNullOrWhiteSpace(pdfPath));
        Assert.True(File.Exists(pdfPath));

        var extractor = new PdfCvTextExtractor();
        await using var stream = File.OpenRead(pdfPath);
        var cvText = extractor.ExtractText(stream, Path.GetFileName(pdfPath));

        var announcement = """
            # Senior .NET & AI Solutions Engineer

            ## Key Requirements
            - 5+ years of production experience with C# and .NET (ASP.NET Core / Blazor)
            - Hands-on experience with Azure or cloud-native distributed systems
            - Experience integrating LLMs, AI agents, or tool-calling workflows
            - Strong knowledge of REST APIs, SQL/NoSQL databases, and automated testing
            - Docker and Kubernetes experience is a strong plus
            """;

        var services = new ServiceCollection();
        services.AddLogging(b => b.AddConsole());
        services.AddHttpClient("CertificationVerifier", c => c.Timeout = TimeSpan.FromSeconds(10));
        await using var sp = services.BuildServiceProvider();

        var options = Options.Create(new AiProviderOptions
        {
            Provider = "Ollama",
            Ollama = new OllamaOptions
            {
                Endpoint = "http://localhost:11434",
                Model = "gemma4:latest"
            }
        });

        var factory = new ChatClientFactory(options);
        var service = new CvEvaluationService(
            factory,
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<ILogger<CvEvaluationService>>());

        var response = await service.EvaluateAsync(cvText, announcement);

        Console.WriteLine($"=== THINKING ({response.Thinking.Length} chars) ===");
        Console.WriteLine(response.Thinking.Length > 400 ? response.Thinking[..400] + "..." : response.Thinking);
        Console.WriteLine("=== RAW JSON ===");
        Console.WriteLine(response.RawJson);
        Console.WriteLine($"=== TOOL CALLS ({response.ToolCalls.Count}) ===");
        foreach (var tc in response.ToolCalls)
        {
            Console.WriteLine($"- {tc.ToolName}: {tc.CertificationUrl} ({tc.CandidateName}) => status={tc.Status} | {tc.Details}");
        }

        Assert.Contains("Jane Doe", response.Result.CandidateName, StringComparison.OrdinalIgnoreCase);
        Assert.InRange(response.Result.MatchScore, 1, 5);
        Assert.NotEmpty(response.Result.Strengths);
        Assert.NotEmpty(response.Result.Skills);
        Assert.NotEmpty(response.Result.Diplomas);
        Assert.NotEmpty(response.Result.Certifications);
        Assert.NotEmpty(response.Result.Summary);
        Assert.NotEmpty(response.ToolCalls);
        Assert.Contains(response.ToolCalls, t => t.CertificationUrl.Contains("azure-architect") && t.Status == CertificationVerificationStatus.Verified);
        Assert.Contains(response.ToolCalls, t => t.CertificationUrl.Contains("cka") && t.Status == CertificationVerificationStatus.NotVerified);
    }
}
