using CvEvaluator.Services;

namespace CvEvaluator.Tests;

public class CvEvaluationParserTests
{
    [Fact]
    public void ParseEvaluationResult_ParsesFencedJson()
    {
        var fenced = """
            Here is the evaluation:
            ```json
            {
              "candidateName": "Alice Martin",
              "matchScore": 4,
              "strengths": ["Strong .NET 10 and Blazor background"],
              "weaknesses": ["Limited Kubernetes production scale"],
              "diplomas": ["MSc Computer Science"],
              "certifications": [
                { "name": "Azure Developer Associate", "url": "https://learn.microsoft.com/cert/1", "verified": true }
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
        Assert.Single(result.Diplomas);
        Assert.Single(result.Certifications);
        Assert.True(result.Certifications[0].Verified);
        Assert.Equal(4, result.Skills.Count);
    }

    [Fact]
    public void ParseEvaluationResult_ThrowsOnInvalidJson()
    {
        Assert.Throws<InvalidOperationException>(() => CvEvaluationService.ParseEvaluationResult("not json at all"));
    }
}
