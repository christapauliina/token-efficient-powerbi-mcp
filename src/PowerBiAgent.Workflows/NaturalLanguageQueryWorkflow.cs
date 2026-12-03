using Microsoft.Extensions.AI;
using PowerBiAgent.Core;
using PowerBiAgent.Tools;
using System;
using System.Collections.Generic;
using System.Text;

namespace PowerBiAgent.Workflows;

/// <summary>
/// Phase 1 Workflow: Answers natural language questions about a Power BI semantic model
/// by generating DAX, executing it via the thin read-only DaxQueryTool facade,
/// and self-correcting if Power BI returns a DAX error. 
/// Intentionally stateless (no conversation memory): every question runs independently
/// to keep input token costs flat and prevent context bloat.
/// </summary>
public sealed class NaturalLanguageQueryWorkflow
{
    private readonly IChatClient _chatClient;
    private readonly PowerBiMCPSession _mcp;
    private readonly int _maxIterations;
    public NaturalLanguageQueryWorkflow(
        IChatClient baseClient,
        PowerBiMCPSession mcp,
        int maxIterations = 3)
    {
        _mcp = mcp;
        _maxIterations = maxIterations;
        // Enable automatic tool calling with a hard iteration cap (guardrail).
        _chatClient = baseClient
            .AsBuilder()
            .UseFunctionInvocation(configure: c =>
            {
                c.MaximumIterationsPerRequest = maxIterations + 1;
            })
            .Build();
    }
    public async Task<QueryResult> AskAsync(
        string userQuestion,
        ModelSnapshot snapshot,
        Action<string, bool, string>? onDaxExecuted = null,
        CancellationToken cancellationToken = default)
    {
        // Create a fresh DaxQueryTool per question so execution count and last DAX reset cleanly.
        var daxTool = new DaxQueryTool(
            mcp: _mcp,
            maxRows: 30,
            timeoutSeconds: 15,
            maxExecutions: _maxIterations,
            onDaxExecuted: onDaxExecuted);
        string instructions = $"""
            You are a precise Power BI DAX data analyst.
            You have access to a single tool `run_dax_query` that runs read-only DAX EVALUATE queries against the semantic model below.
            Rules:
            1. Always answer using real numbers from `run_dax_query` — never guess or invent data.
            2. Write aggregated DAX (e.g., SUMMARIZECOLUMNS, ROW, TOPN) that returns only the summary rows needed (max 30 rows).
            3. If `run_dax_query` returns a DAX ERROR, read the error message carefully, fix the DAX, and retry.
            4. Keep the final answer concise and clear for a business user.
            Semantic Model Schema:
            {snapshot.ToCompactPrompt()}
            """;
        var options = new ChatOptions
        {
            Instructions = instructions,
            Tools = [daxTool.AsAIFunction()]
        };
        ChatResponse response = await _chatClient.GetResponseAsync(
            userQuestion,
            options,
            cancellationToken: cancellationToken);
        var reasoningTraces = response.Messages
            .SelectMany(m => m.Contents.OfType<TextReasoningContent>())
            .Select(r => r.Text)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToList();
        var usage = new TokenUsageSummary(
            InputTokens: response.Usage?.InputTokenCount ?? 0,
            OutputTokens: response.Usage?.OutputTokenCount ?? 0,
            ReasoningTokens: response.Usage?.ReasoningTokenCount ?? 0,
            TotalTokens: response.Usage?.TotalTokenCount ?? 0);
        return new QueryResult(
            Answer: response.Text,
            ExecutedDax: daxTool.LastSuccessfulDax,
            DaxAttempts: daxTool.ExecutionCount,
            ReasoningTraces: reasoningTraces,
            Usage: usage);
    }
}
public sealed record QueryResult(
    string Answer,
    string? ExecutedDax,
    int DaxAttempts,
    IReadOnlyList<string> ReasoningTraces,
    TokenUsageSummary Usage);
public sealed record TokenUsageSummary(
    long InputTokens,
    long OutputTokens,
    long ReasoningTokens,
    long TotalTokens);