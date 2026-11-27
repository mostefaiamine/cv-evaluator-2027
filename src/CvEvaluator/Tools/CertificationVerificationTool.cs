using System.ComponentModel;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using CvEvaluator.Models;

namespace CvEvaluator.Tools;

public sealed partial class CertificationVerificationTool(HttpClient httpClient)
{
    private readonly List<ToolCallTrace> _traces = [];

    public IReadOnlyList<ToolCallTrace> Traces => _traces;

    [Description("Verifies a candidate's certification by making an HTTP GET request to the certification URL and checking whether the page content contains the candidate's name.")]
    public async Task<string> VerifyCertificationAsync(
        [Description("The full HTTP or HTTPS URL of the certification credential page.")] string certificationUrl,
        [Description("The full name of the candidate to look for on the certification page.")] string candidateName)
    {
        var cleanUrl = (certificationUrl ?? string.Empty).Trim();
        var cleanName = (candidateName ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(cleanUrl) ||
            !Uri.TryCreate(cleanUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return RecordAndSerialize(cleanUrl, cleanName, false, "Invalid or unsupported URL (must be http or https).");
        }

        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return RecordAndSerialize(cleanUrl, cleanName, false, "Candidate name was empty.");
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("User-Agent", "CvEvaluatorAgent/1.0 (+https://localhost)");
            request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,text/plain,application/json;q=0.9,*/*;q=0.8");

            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead);
            if (!response.IsSuccessStatusCode)
            {
                return RecordAndSerialize(
                    cleanUrl,
                    cleanName,
                    false,
                    $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            var rawContent = await response.Content.ReadAsStringAsync();
            var verified = PageContainsCandidateName(rawContent, cleanName);

            var details = verified
                ? $"HTTP {(int)response.StatusCode} OK — Candidate name '{cleanName}' found on page."
                : $"HTTP {(int)response.StatusCode} OK — Candidate name '{cleanName}' was not found on page.";

            return RecordAndSerialize(cleanUrl, cleanName, verified, details);
        }
        catch (TaskCanceledException)
        {
            return RecordAndSerialize(cleanUrl, cleanName, false, "Request timed out while fetching certification URL.");
        }
        catch (Exception ex)
        {
            return RecordAndSerialize(cleanUrl, cleanName, false, $"HTTP request failed: {ex.Message}");
        }
    }

    internal static bool PageContainsCandidateName(string pageContent, string candidateName)
    {
        if (string.IsNullOrWhiteSpace(pageContent) || string.IsNullOrWhiteSpace(candidateName))
        {
            return false;
        }

        // 1. Direct case-insensitive check on raw content
        if (pageContent.Contains(candidateName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // 2. Strip HTML tags, decode HTML entities, and normalize whitespace
        var withoutTags = HtmlTagRegex().Replace(pageContent, " ");
        var decoded = WebUtility.HtmlDecode(withoutTags);
        var normalizedPage = WhitespaceRegex().Replace(decoded, " ").Trim();
        var normalizedName = WhitespaceRegex().Replace(candidateName, " ").Trim();

        return normalizedPage.Contains(normalizedName, StringComparison.OrdinalIgnoreCase);
    }

    private string RecordAndSerialize(string url, string candidateName, bool verified, string details)
    {
        _traces.Add(new ToolCallTrace
        {
            ToolName = nameof(VerifyCertificationAsync),
            CertificationUrl = url,
            CandidateName = candidateName,
            Verified = verified,
            Details = details
        });

        return JsonSerializer.Serialize(new
        {
            url,
            candidateName,
            verified,
            details
        });
    }

    [GeneratedRegex("<[^>]+>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();
}
