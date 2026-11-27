using System.Net;
using System.Text;
using System.Text.Json;
using CvEvaluator.Models;
using CvEvaluator.Tools;

namespace CvEvaluator.Tests;

public class CertificationVerificationToolTests
{
    [Fact]
    public async Task VerifyCertificationAsync_ReturnsVerified_WhenPageContainsCandidateName()
    {
        var handler = new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html><body><h1>Certificate</h1><p>Awarded to <strong>Jane   Doe</strong></p></body></html>", Encoding.UTF8, "text/html")
            });

        var tool = new CertificationVerificationTool(new HttpClient(handler));

        var json = await tool.VerifyCertificationAsync("https://certs.example.com/12345", "Jane Doe");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("verified", doc.RootElement.GetProperty("status").GetString());
        Assert.Single(tool.Traces);
        Assert.Equal(CertificationVerificationStatus.Verified, tool.Traces[0].Status);
    }

    [Fact]
    public async Task VerifyCertificationAsync_ReturnsNotVerified_WhenCandidateNameNotFound()
    {
        var handler = new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html><body><p>Awarded to John Smith</p></body></html>", Encoding.UTF8, "text/html")
            });

        var tool = new CertificationVerificationTool(new HttpClient(handler));

        var json = await tool.VerifyCertificationAsync("https://certs.example.com/999", "Jane Doe");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("not_verified", doc.RootElement.GetProperty("status").GetString());
        Assert.Single(tool.Traces);
        Assert.Equal(CertificationVerificationStatus.NotVerified, tool.Traces[0].Status);
    }

    [Fact]
    public async Task VerifyCertificationAsync_ReturnsUnknown_OnHttpNotFound()
    {
        var handler = new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.NotFound));

        var tool = new CertificationVerificationTool(new HttpClient(handler));

        var json = await tool.VerifyCertificationAsync("https://certs.example.com/missing", "Jane Doe");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("unknown", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal(CertificationVerificationStatus.Unknown, tool.Traces[0].Status);
        Assert.Contains("404", doc.RootElement.GetProperty("details").GetString());
    }

    [Fact]
    public async Task VerifyCertificationAsync_ReturnsUnknown_OnNetworkException()
    {
        var handler = new StubHttpMessageHandler(_ =>
            throw new HttpRequestException("No internet connection"));

        var tool = new CertificationVerificationTool(new HttpClient(handler));

        var json = await tool.VerifyCertificationAsync("https://certs.example.com/offline", "Jane Doe");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("unknown", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal(CertificationVerificationStatus.Unknown, tool.Traces[0].Status);
    }

    [Fact]
    public async Task VerifyCertificationAsync_ReturnsUnknown_OnInvalidUrl()
    {
        var handler = new StubHttpMessageHandler(_ => throw new InvalidOperationException("Should not be called"));
        var tool = new CertificationVerificationTool(new HttpClient(handler));

        var json = await tool.VerifyCertificationAsync("not-a-valid-url", "Jane Doe");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("unknown", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal(CertificationVerificationStatus.Unknown, tool.Traces[0].Status);
    }

    [Fact]
    public async Task VerifyCertificationAsync_ReturnsVerified_WhenFirstAndLastNameAreReversed()
    {
        var handler = new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html><body><p>Issued to <span>Jane</span> <span>Doe</span></p></body></html>", Encoding.UTF8, "text/html")
            });

        var tool = new CertificationVerificationTool(new HttpClient(handler));

        var json = await tool.VerifyCertificationAsync("https://certs.example.com/reversed", "DOE, Jane");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("verified", doc.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task VerifyCertificationAsync_ReturnsVerified_WithAccentsAndMiddleName()
    {
        var handler = new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html><body><p>Certificate awarded to Elodie Marie Muller</p></body></html>", Encoding.UTF8, "text/html")
            });

        var tool = new CertificationVerificationTool(new HttpClient(handler));

        var json = await tool.VerifyCertificationAsync("https://certs.example.com/accents", "MÜLLER Élodie");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("verified", doc.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task VerifyCertificationAsync_ReturnsNotVerified_WhenNamePartsAreFarApart()
    {
        var filler = string.Join(" ", Enumerable.Repeat("word", 25));
        var handler = new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"<html><body><p>Jane {filler} Doe</p></body></html>", Encoding.UTF8, "text/html")
            });

        var tool = new CertificationVerificationTool(new HttpClient(handler));

        var json = await tool.VerifyCertificationAsync("https://certs.example.com/far", "Jane Doe");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("not_verified", doc.RootElement.GetProperty("status").GetString());
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
