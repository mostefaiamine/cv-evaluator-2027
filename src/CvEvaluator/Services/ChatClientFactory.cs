using Anthropic;
using Anthropic.Core;
using CvEvaluator.Configuration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp;
using OpenAI;

namespace CvEvaluator.Services;

public interface IChatClientFactory
{
    IChatClient CreateChatClient();
    AiProviderOptions Options { get; }
}

public sealed class ChatClientFactory(IOptions<AiProviderOptions> options) : IChatClientFactory
{
    public AiProviderOptions Options => options.Value;

    public IChatClient CreateChatClient()
    {
        var cfg = options.Value;
        var provider = (cfg.Provider ?? "Ollama").Trim();

        IChatClient innerClient = provider.ToLowerInvariant() switch
        {
            "ollama" => CreateOllamaClient(cfg.Ollama),
            "openai" => CreateOpenAiClient(cfg.OpenAI),
            "anthropic" => CreateAnthropicClient(cfg.Anthropic),
            _ => throw new InvalidOperationException(
                $"Unsupported AI provider '{cfg.Provider}'. Supported values in appsettings.json are: Ollama, OpenAI, Anthropic.")
        };

        return innerClient
            .AsBuilder()
            .UseFunctionInvocation()
            .Build();
    }

    private static IChatClient CreateOllamaClient(OllamaOptions opts)
    {
        if (string.IsNullOrWhiteSpace(opts.Endpoint) || !Uri.TryCreate(opts.Endpoint, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException("AiProvider:Ollama:Endpoint must be a valid absolute URI (e.g., http://localhost:11434).");
        }

        if (string.IsNullOrWhiteSpace(opts.Model))
        {
            throw new InvalidOperationException("AiProvider:Ollama:Model must be configured (e.g., gemma4:latest).");
        }

        return new OllamaApiClient(uri, opts.Model);
    }

    private static IChatClient CreateOpenAiClient(OpenAiOptions opts)
    {
        if (string.IsNullOrWhiteSpace(opts.ApiKey))
        {
            throw new InvalidOperationException(
                "AiProvider:OpenAI:ApiKey is not configured. Set it in appsettings.Development.json, user secrets, or environment variables.");
        }

        var model = string.IsNullOrWhiteSpace(opts.Model) ? "gpt-4o" : opts.Model;
        return new OpenAIClient(opts.ApiKey)
            .GetChatClient(model)
            .AsIChatClient();
    }

    private static IChatClient CreateAnthropicClient(AnthropicOptions opts)
    {
        if (string.IsNullOrWhiteSpace(opts.ApiKey))
        {
            throw new InvalidOperationException(
                "AiProvider:Anthropic:ApiKey is not configured. Set it in appsettings.Development.json, user secrets, or environment variables.");
        }

        var model = string.IsNullOrWhiteSpace(opts.Model) ? "claude-sonnet-4-20250514" : opts.Model;
        var client = new AnthropicClient(new ClientOptions { ApiKey = opts.ApiKey });
        return client.AsIChatClient(model);
    }
}
