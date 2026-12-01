using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using CvEvaluator.Models;
using CvEvaluator.Tools;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace CvEvaluator.Services;

public interface ICvEvaluationService
{
    Task<EvaluationResponse> EvaluateAsync(
        string cvText,
        string jobAnnouncementMarkdown,
        Func<EvaluationProgress, Task>? onProgress = null,
        CancellationToken cancellationToken = default);
}

public sealed partial class CvEvaluationService(
    IChatClientFactory chatClientFactory,
    IHttpClientFactory httpClientFactory,
    ILogger<CvEvaluationService> logger) : ICvEvaluationService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private const string ResearchInstructions = """
        You are an expert technical recruiter and HR evaluator AI agent.
        Compare the candidate's CV against the Markdown job announcement.

        CRITICAL TOOL CALLING RULE:
        - Identify the candidate's full name from the CV.
        - Identify every certification listed in the CV and any associated URL (from the text or embedded hyperlinks).
        - For EVERY certification that has an http/https URL, you MUST call the `VerifyCertificationAsync` tool with that exact URL and the candidate's full name.
        - NEVER guess or assume a certification is verified without calling `VerifyCertificationAsync`.

        STRICT MATCH SCORING RUBRIC (1 to 5 — evaluate strictly against the job's CORE requirements, NOT general seniority):
        - 5 (Exceptional Match): Directly meets virtually all mandatory requirements AND has proven production experience with the role's primary technologies/domain.
        - 4 (Strong Match): Directly meets almost all mandatory requirements in the primary stack/domain, with only minor or nice-to-have gaps.
        - 3 (Partial Match): Directly covers about half of the core stack/requirements, or has one significant core gap while directly matching the other primary requirements.
        - 2 (Weak Match): Missing the primary/headline technologies or core skills of the role (even if very senior in another stack). Adjacent or transferable skills (e.g., C#/.NET + Angular/Vue when the job requires Node.js + React) MUST NOT be scored above 2.
        - 1 (No Match): Different profession or domain with virtually no overlap in core requirements (e.g., software developer applying for Senior Accountant).

        ANTI-HALO-EFFECT RULE:
        - NEVER inflate `matchScore` because the candidate is highly senior, has a PhD, or is impressive in a *different* tech stack.
        - If the candidate lacks direct experience in the primary technologies/skills named in the job title and core requirements, `matchScore` MUST be 2 or lower.

        After all certification URLs have been verified with the tool, summarize your findings clearly:
        - Candidate name
        - Match score (1 to 5 strictly following the rubric above)
        - Strengths relative to the job announcement
        - Weaknesses / gaps relative to the job announcement
        - Interview questions (3 to 5 concise, role-specific questions focused on candidate gaps/weaknesses and any certifications marked "not_verified" or "unknown")
        - Diplomas
        - Certifications (with exact URL and exact three-state status from VerifyCertificationAsync: "verified", "not_verified", or "unknown")
        - Skills
        - Executive summary (2-4 sentences)
        """;

    private const string FormattingInstructions = """
        You are a strict JSON formatter. Convert the provided candidate evaluation report and certification tool verification results into a single valid JSON object.

        You MUST populate EVERY field using these exact JSON property names:
        {
          "candidateName": "Full name of the candidate",
          "matchScore": 4,
          "strengths": ["Concrete strength 1", "Concrete strength 2"],
          "weaknesses": ["Concrete weakness or gap 1"],
          "interviewQuestions": ["Targeted interview question 1", "Targeted interview question 2", "Targeted interview question 3"],
          "diplomas": ["Degree or diploma 1"],
          "certifications": [
            { "name": "Certification name", "url": "https://... or null", "verified": "verified" }
          ],
          "skills": ["Skill 1", "Skill 2"],
          "summary": "2-4 sentence executive summary."
        }

        Rules:
        - `matchScore` must be an integer from 1 to 5.
        - `candidateName`, `strengths`, `weaknesses`, `interviewQuestions`, `diplomas`, `certifications`, `skills`, and `summary` MUST all be populated from the report.
        - `interviewQuestions` MUST contain 3 to 5 concise, role-specific questions focused on the candidate's gaps, weaknesses, and any certifications marked `not_verified` or `unknown`.
        - For `certifications`, `verified` MUST be one of three exact strings:
          * `"verified"` ONLY if the Authoritative Certification Tool Verification Results returned `"Status": "verified"`
          * `"not_verified"` ONLY if the Authoritative Certification Tool Verification Results returned `"Status": "not_verified"`
          * `"unknown"` if the tool returned `"Status": "unknown"`, if no URL was provided, or if verification could not be completed.
        - Output ONLY the raw JSON object (no markdown fences, no extra text).
        """;

    public async Task<EvaluationResponse> EvaluateAsync(
        string cvText,
        string jobAnnouncementMarkdown,
        Func<EvaluationProgress, Task>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(cvText))
        {
            throw new ArgumentException("CV text cannot be empty.", nameof(cvText));
        }

        if (string.IsNullOrWhiteSpace(jobAnnouncementMarkdown))
        {
            throw new ArgumentException("Job announcement cannot be empty.", nameof(jobAnnouncementMarkdown));
        }

        var sw = Stopwatch.StartNew();
        var httpClient = httpClientFactory.CreateClient("CertificationVerifier");
        var verificationTool = new CertificationVerificationTool(httpClient);
        var chatClient = chatClientFactory.CreateChatClient();

        logger.LogInformation(
            "Starting CV evaluation using provider {Provider} ({Model})",
            chatClientFactory.Options.Provider,
            chatClientFactory.Options.ActiveModel);

        await ReportProgressAsync(onProgress, new EvaluationProgress
        {
            Status = "Analyzing CV against job announcement..."
        });

        var researchChatOptions = new ChatOptions
        {
            Instructions = ResearchInstructions,
            Tools = [AIFunctionFactory.Create(verificationTool.VerifyCertificationAsync)],
            Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Medium }
        };

        // Step 1: Streaming tool-calling agent (captures live TextReasoningContent + tool calls)
        var evaluationAgent = new ChatClientAgent(chatClient, new ChatClientAgentOptions
        {
            Name = "CvEvaluatorAgent",
            ChatOptions = researchChatOptions
        });

        var evaluationPrompt = $"""
            ## Job Announcement (Markdown)
            {jobAnnouncementMarkdown.Trim()}

            ## Candidate CV (Extracted from PDF)
            {cvText.Trim()}

            Compare the candidate CV against the job announcement. Remember to call `VerifyCertificationAsync` for every certification URL before giving your final evaluation.
            """;

        var thinkingBuilder = new StringBuilder();
        var analysisBuilder = new StringBuilder();

        await foreach (var update in evaluationAgent.RunStreamingAsync(evaluationPrompt, cancellationToken: cancellationToken))
        {
            foreach (var content in update.Contents)
            {
                switch (content)
                {
                    case TextReasoningContent reasoning when !string.IsNullOrEmpty(reasoning.Text):
                        thinkingBuilder.Append(reasoning.Text);
                        await ReportProgressAsync(onProgress, new EvaluationProgress
                        {
                            Status = "Model is reasoning...",
                            ThinkingDelta = reasoning.Text
                        });
                        break;

                    case FunctionCallContent functionCall:
                        await ReportProgressAsync(onProgress, new EvaluationProgress
                        {
                            Status = $"Calling tool: {functionCall.Name}..."
                        });
                        break;

                    case TextContent text when !string.IsNullOrEmpty(text.Text):
                        analysisBuilder.Append(text.Text);
                        break;
                }
            }
        }

        var analysisText = analysisBuilder.ToString().Trim();

        await ReportProgressAsync(onProgress, new EvaluationProgress
        {
            Status = "Formatting structured JSON report..."
        });

        // Step 2: Structured output agent enforcing the exact CvEvaluationResult JSON schema
        var formatterAgent = new ChatClientAgent(chatClient, new ChatClientAgentOptions
        {
            Name = "CvEvaluationFormatterAgent",
            ChatOptions = new ChatOptions
            {
                Instructions = FormattingInstructions,
                ResponseFormat = ChatResponseFormat.ForJsonSchema(
                    AIJsonUtilities.CreateJsonSchema(typeof(CvEvaluationResult)),
                    schemaName: nameof(CvEvaluationResult),
                    schemaDescription: "Structured CV evaluation against a job announcement.")
            }
        });

        var toolTraceSummary = verificationTool.Traces.Count == 0
            ? "No certification URLs were verified."
            : JsonSerializer.Serialize(verificationTool.Traces, JsonOptions);

        var formattingPrompt = $"""
            ## Evaluation Analysis
            {analysisText}

            ## Authoritative Certification Tool Verification Results
            {toolTraceSummary}

            Convert the above into the exact `CvEvaluationResult` JSON object.
            """;

        var structuredResponse = await formatterAgent.RunAsync(formattingPrompt, cancellationToken: cancellationToken);
        sw.Stop();

        var rawText = structuredResponse.Text ?? string.Empty;
        var parsedResult = ParseEvaluationResult(rawText);
        parsedResult.MatchScore = Math.Clamp(parsedResult.MatchScore, 1, 5);

        var formattedJson = JsonSerializer.Serialize(parsedResult, JsonOptions);

        return new EvaluationResponse
        {
            Result = parsedResult,
            RawJson = formattedJson,
            Provider = chatClientFactory.Options.Provider,
            Model = chatClientFactory.Options.ActiveModel,
            ElapsedMilliseconds = sw.ElapsedMilliseconds,
            Thinking = thinkingBuilder.ToString().Trim(),
            ToolCalls = verificationTool.Traces
        };
    }

    private static Task ReportProgressAsync(Func<EvaluationProgress, Task>? onProgress, EvaluationProgress progress)
        => onProgress is null ? Task.CompletedTask : onProgress(progress);

    internal static CvEvaluationResult ParseEvaluationResult(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            throw new InvalidOperationException("The AI agent returned an empty response.");
        }

        var cleaned = ExtractJsonPayload(rawText);

        try
        {
            var result = JsonSerializer.Deserialize<CvEvaluationResult>(cleaned, JsonOptions);
            if (result is null)
            {
                throw new InvalidOperationException("Deserialized evaluation result was null.");
            }

            result.Strengths ??= [];
            result.Weaknesses ??= [];
            result.InterviewQuestions ??= [];
            result.Diplomas ??= [];
            result.Certifications ??= [];
            result.Skills ??= [];
            return result;
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"The AI agent did not return valid JSON matching the expected schema. Raw output: {rawText}", ex);
        }
    }

    internal static string ExtractJsonPayload(string rawText)
    {
        var trimmed = rawText.Trim();

        // Strip markdown ```json ... ``` fences if a model wraps the JSON
        var fenceMatch = JsonFenceRegex().Match(trimmed);
        if (fenceMatch.Success)
        {
            return fenceMatch.Groups[1].Value.Trim();
        }

        // Otherwise extract the outermost JSON object { ... }
        var firstBrace = trimmed.IndexOf('{');
        var lastBrace = trimmed.LastIndexOf('}');
        if (firstBrace >= 0 && lastBrace > firstBrace)
        {
            return trimmed[firstBrace..(lastBrace + 1)];
        }

        return trimmed;
    }

    [GeneratedRegex(@"```(?:json)?\s*([\s\S]*?)\s*```", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex JsonFenceRegex();
}
