using System.ComponentModel;
using System.Text.Json.Serialization;

namespace CvEvaluator.Models;

public sealed class CvEvaluationResult
{
    [JsonPropertyName("candidateName")]
    [Description("Full name of the candidate extracted from the CV.")]
    public string CandidateName { get; set; } = string.Empty;

    [JsonPropertyName("matchScore")]
    [Description("Overall match score from 1 (weakest fit) to 5 (strongest fit) comparing the CV to the job announcement.")]
    public int MatchScore { get; set; }

    [JsonPropertyName("strengths")]
    [Description("Array of candidate strengths specifically relevant to the job announcement.")]
    public List<string> Strengths { get; set; } = [];

    [JsonPropertyName("weaknesses")]
    [Description("Array of candidate weaknesses, missing requirements, or gaps relative to the job announcement.")]
    public List<string> Weaknesses { get; set; } = [];

    [JsonPropertyName("interviewQuestions")]
    [Description("Three to five concise, role-specific interview questions targeting the candidate's gaps, weaknesses, and any unverified or unknown certifications.")]
    public List<string> InterviewQuestions { get; set; } = [];

    [JsonPropertyName("diplomas")]
    [Description("List of academic diplomas or degrees found in the CV, if any.")]
    public List<string> Diplomas { get; set; } = [];

    [JsonPropertyName("certifications")]
    [Description("List of professional certifications found in the CV, including their URL (if any) and three-state verification status.")]
    public List<CertificationInfo> Certifications { get; set; } = [];

    [JsonPropertyName("skills")]
    [Description("List of technical and professional skills extracted from the CV.")]
    public List<string> Skills { get; set; } = [];

    [JsonPropertyName("summary")]
    [Description("Concise executive summary evaluating how well the candidate fits the role.")]
    public string Summary { get; set; } = string.Empty;
}

public sealed class CertificationInfo
{
    [JsonPropertyName("name")]
    [Description("Name of the certification.")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    [Description("Verification URL associated with the certification, or null if none was provided in the CV.")]
    public string? Url { get; set; }

    [JsonPropertyName("verified")]
    [Description("Three-state verification status from VerifyCertificationAsync: 'verified' (page loaded and contains candidate name), 'not_verified' (page loaded but candidate name was not found), or 'unknown' (no URL, HTTP error, timeout, no internet, or exception).")]
    public CertificationVerificationStatus Verified { get; set; } = CertificationVerificationStatus.Unknown;
}

[JsonConverter(typeof(JsonStringEnumConverter<CertificationVerificationStatus>))]
public enum CertificationVerificationStatus
{
    [JsonStringEnumMemberName("unknown")]
    Unknown = 0,

    [JsonStringEnumMemberName("verified")]
    Verified = 1,

    [JsonStringEnumMemberName("not_verified")]
    NotVerified = 2
}
