namespace CvEvaluator.Configuration;

public sealed class AiProviderOptions
{
    public const string SectionName = "AiProvider";

    /// <summary>
    /// Active provider: "Ollama", "OpenAI", or "Anthropic".
    /// </summary>
    public string Provider { get; set; } = "Ollama";

    public OllamaOptions Ollama { get; set; } = new();
    public OpenAiOptions OpenAI { get; set; } = new();
    public AnthropicOptions Anthropic { get; set; } = new();

    public string ActiveModel => Provider.Trim().ToLowerInvariant() switch
    {
        "openai" => OpenAI.Model,
        "anthropic" => Anthropic.Model,
        _ => Ollama.Model
    };
}

public sealed class OllamaOptions
{
    public string Endpoint { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "gemma4:latest";
}

public sealed class OpenAiOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gpt-4o";
}

public sealed class AnthropicOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "claude-sonnet-4-20250514";
}
