using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CvEvaluator.Models;

namespace CvEvaluator.Tools;

public sealed partial class CertificationVerificationTool(HttpClient httpClient)
{
    private readonly List<ToolCallTrace> _traces = [];

    public IReadOnlyList<ToolCallTrace> Traces => _traces;

    [Description("Verifies a candidate's certification by making an HTTP GET request to the certification URL and checking whether the page content contains the candidate's name. Returns status 'verified', 'not_verified', or 'unknown' (if unreachable, HTTP error, timeout, or exception).")]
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
            return RecordAndSerialize(
                cleanUrl,
                cleanName,
                CertificationVerificationStatus.Unknown,
                "Invalid or unsupported URL (must be http or https).");
        }

        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return RecordAndSerialize(
                cleanUrl,
                cleanName,
                CertificationVerificationStatus.Unknown,
                "Candidate name was empty.");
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
                    CertificationVerificationStatus.Unknown,
                    $"HTTP {(int)response.StatusCode} {response.ReasonPhrase} — Unable to verify.");
            }

            var rawContent = await response.Content.ReadAsStringAsync();
            var isMatch = PageContainsCandidateName(rawContent, cleanName);

            var status = isMatch
                ? CertificationVerificationStatus.Verified
                : CertificationVerificationStatus.NotVerified;

            var details = isMatch
                ? $"HTTP {(int)response.StatusCode} OK — Candidate name '{cleanName}' found on page."
                : $"HTTP {(int)response.StatusCode} OK — Candidate name '{cleanName}' was not found on page.";

            return RecordAndSerialize(cleanUrl, cleanName, status, details);
        }
        catch (TaskCanceledException)
        {
            return RecordAndSerialize(
                cleanUrl,
                cleanName,
                CertificationVerificationStatus.Unknown,
                "Request timed out while fetching certification URL.");
        }
        catch (HttpRequestException ex)
        {
            return RecordAndSerialize(
                cleanUrl,
                cleanName,
                CertificationVerificationStatus.Unknown,
                $"Network or connection error (no internet or unreachable host): {ex.Message}");
        }
        catch (Exception ex)
        {
            return RecordAndSerialize(
                cleanUrl,
                cleanName,
                CertificationVerificationStatus.Unknown,
                $"Unexpected error while verifying certification: {ex.Message}");
        }
    }

    internal static bool PageContainsCandidateName(string pageContent, string candidateName)
    {
        if (string.IsNullOrWhiteSpace(pageContent) || string.IsNullOrWhiteSpace(candidateName))
        {
            return false;
        }

        // Strip HTML tags and decode HTML entities first
        var withoutTags = HtmlTagRegex().Replace(pageContent, " ");
        var decoded = WebUtility.HtmlDecode(withoutTags);

        var normalizedPage = NormalizeForComparison(decoded);
        var normalizedName = NormalizeForComparison(candidateName);

        if (string.IsNullOrWhiteSpace(normalizedPage) || string.IsNullOrWhiteSpace(normalizedName))
        {
            return false;
        }

        // 1. Direct normalized full-name match (handles exact order, accents, punctuation, extra spaces)
        if (normalizedPage.Contains(normalizedName, StringComparison.Ordinal))
        {
            return true;
        }

        // 2. Token-based order-independent proximity match:
        //    Handles "LAST First" vs "First LAST", "Last, First", middle initials/names, etc.
        var allNameTokens = normalizedName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var nameTokens = allNameTokens.Where(t => t.Length >= 2).Distinct(StringComparer.Ordinal).ToArray();
        if (nameTokens.Length == 0)
        {
            nameTokens = allNameTokens.Distinct(StringComparer.Ordinal).ToArray();
        }

        var pageWords = normalizedPage.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (nameTokens.Length == 1)
        {
            return pageWords.Contains(nameTokens[0], StringComparer.Ordinal);
        }

        // Sliding window over page words: all name tokens must appear within a compact window
        // (allows middle names/initials or labels between parts, while avoiding false positives across distant sections)
        var maxWindowWords = Math.Max(nameTokens.Length + 3, 6);
        var required = new HashSet<string>(nameTokens, StringComparer.Ordinal);

        for (var i = 0; i < pageWords.Length; i++)
        {
            if (!required.Contains(pageWords[i]))
            {
                continue;
            }

            var found = new HashSet<string>(StringComparer.Ordinal) { pageWords[i] };
            var end = Math.Min(pageWords.Length, i + maxWindowWords);

            for (var j = i + 1; j < end; j++)
            {
                if (required.Contains(pageWords[j]))
                {
                    found.Add(pageWords[j]);
                    if (found.Count == required.Count)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static string NormalizeForComparison(string input)
    {
        var decomposed = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);

        foreach (var ch in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
            else
            {
                sb.Append(' ');
            }
        }

        return WhitespaceRegex().Replace(sb.ToString(), " ").Trim();
    }

    private string RecordAndSerialize(string url, string candidateName, CertificationVerificationStatus status, string details)
    {
        _traces.Add(new ToolCallTrace
        {
            ToolName = nameof(VerifyCertificationAsync),
            CertificationUrl = url,
            CandidateName = candidateName,
            Status = status,
            Details = details
        });

        var statusString = status switch
        {
            CertificationVerificationStatus.Verified => "verified",
            CertificationVerificationStatus.NotVerified => "not_verified",
            _ => "unknown"
        };

        return JsonSerializer.Serialize(new
        {
            url,
            candidateName,
            status = statusString,
            details
        });
    }

    [GeneratedRegex("<[^>]+>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();
}
