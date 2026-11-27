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

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
