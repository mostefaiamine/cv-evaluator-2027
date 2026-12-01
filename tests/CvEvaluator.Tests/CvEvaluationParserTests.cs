using CvEvaluator.Models;
using CvEvaluator.Services;

namespace CvEvaluator.Tests;

public class CvEvaluationParserTests
{
    [Fact]
    public void ParseEvaluationResult_ParsesFencedJsonWithThreeStateCertificationStatus()
    {
        var fenced = """
            Here is the evaluation:
            ```json
            {
              "candidateName": "Alice Martin",
              "matchScore": 4,
              "strengths": ["Strong .NET 10 and Blazor background"],
              "weaknesses": ["Limited Kubernetes production scale"],
              "interviewQuestions": [
                "Can you describe a production incident you handled in Kubernetes and how you resolved it?",
                "Which observability stack have you used to monitor Kubernetes workloads at scale?",
                "How would you validate ownership of your AWS SAA certification when verification is unavailable?"
              ],
              "diplomas": ["MSc Computer Science"],
              "certifications": [
                { "name": "Azure Developer Associate", "url": "https://learn.microsoft.com/cert/1", "verified": "verified" },
                { "name": "CKA", "url": "https://cncf.io/cert/2", "verified": "not_verified" },
                { "name": "AWS SAA", "url": "https://offline.example.com/cert/3", "verified": "unknown" }
              ],
              "skills": ["C#", ".NET", "Blazor", "Azure"],
              "summary": "Strong candidate for the Senior .NET role."
            }
            ```
            """;

        var result = CvEvaluationService.ParseEvaluationResult(fenced);

        Assert.Equal("Alice Martin", result.CandidateName);
        Assert.Equal(4, result.MatchScore);
        Assert.Single(result.Strengths);
        Assert.Single(result.Weaknesses);
        Assert.Equal(3, result.InterviewQuestions.Count);
        Assert.Single(result.Diplomas);
        Assert.Equal(3, result.Certifications.Count);
        Assert.Equal(CertificationVerificationStatus.Verified, result.Certifications[0].Verified);
        Assert.Equal(CertificationVerificationStatus.NotVerified, result.Certifications[1].Verified);
        Assert.Equal(CertificationVerificationStatus.Unknown, result.Certifications[2].Verified);
        Assert.Equal(4, result.Skills.Count);
    }

    [Fact]
    public void ParseEvaluationResult_ThrowsOnInvalidJson()
    {
        Assert.Throws<InvalidOperationException>(() => CvEvaluationService.ParseEvaluationResult("not json at all"));
    }
}
