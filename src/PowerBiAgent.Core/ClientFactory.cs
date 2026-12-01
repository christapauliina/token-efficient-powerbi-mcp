using System.ClientModel;
using DotNetEnv;
using Microsoft.Extensions.AI;
using OpenAI;

namespace PowerBiAgent.Core;

public static class ClientFactory
{
    /// <summary>
    /// Creates an IChatClient for reasoning tasks.
    /// </summary>
    public static IChatClient CreateReasoningClient()
    {
        Env.TraversePath().Load();
        string model = GetRequiredEnv("MODEL");
        return CreateClient(model);
    }
    /// <summary>
    /// Creates an IChatClient for simpler tasks (uses FAST_MODEL, falls back to MODEL if unset).
    /// </summary>
    public static IChatClient CreateFastClient()
    {
        Env.TraversePath().Load();
        string? fastModel = Environment.GetEnvironmentVariable("FAST_MODEL");
        string model = string.IsNullOrWhiteSpace(fastModel)
            ? GetRequiredEnv("MODEL")
            : fastModel;
        return CreateClient(model);
    }
#pragma warning disable OPENAI001 // Responses API is marked experimental in the .NET OpenAI SDK.
    private static IChatClient CreateClient(string model)
    {
        Uri endpoint = new(GetRequiredEnv("ENDPOINT"));
        string apiKey = GetRequiredEnv("API_KEY");
        var options = new OpenAIClientOptions { Endpoint = endpoint };
        return new OpenAIClient(new ApiKeyCredential(apiKey), options)
            .GetResponsesClient()
            .AsIChatClient(model);
    }
#pragma warning restore OPENAI001
    /// <summary>
    /// Checks for the presence of a required environment variable and returns its value, or throws an exception if it's missing.
    /// </summary>
    private static string GetRequiredEnv(string key) =>
        Environment.GetEnvironmentVariable(key)
        ?? throw new InvalidOperationException($"Missing required environment variable: {key}. Check your .env file.");
}
