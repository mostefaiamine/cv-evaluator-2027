namespace CvEvaluator.Models;

public sealed class EvaluationResponse
{
    public required CvEvaluationResult Result { get; init; }
    public required string RawJson { get; init; }
    public required string Provider { get; init; }
    public required string Model { get; init; }
    public long ElapsedMilliseconds { get; init; }
    public string Thinking { get; init; } = string.Empty;
    public IReadOnlyList<ToolCallTrace> ToolCalls { get; init; } = [];
}

public sealed class EvaluationProgress
{
    public string? Status { get; init; }
    public string? ThinkingDelta { get; init; }
}

public sealed class ToolCallTrace
{
    public required string ToolName { get; init; }
    public required string CertificationUrl { get; init; }
    public required string CandidateName { get; init; }
    public CertificationVerificationStatus Status { get; init; }
    public required string Details { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}
