using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerBiAgent.Core;

namespace PowerBiAgent.Tools;

/// <summary>
/// Thin, read-only C# tool facade over Power BI MCP's dax_query_operations.
/// Why a facade instead of passing raw MCP tools to the LLM?
/// 1. Token savings: exposes a ~60-token schema instead of ~12,500 tokens for all 21 MCP mega-tools.
/// 2. Security: enforces read-only DAX execution in C# code (never relies on the system prompt alone).
/// 3. Guardrails: caps rows, response size, timeout, and retry count so a bad query cannot blow up costs.
/// </summary>
public sealed class DaxQueryTool
{
    private readonly PowerBiMCPSession _mcp;
    // maxRows: 30 is a soft guardrail to nudge the LLM into writing aggregated DAX (e.g., SUMMARIZE
    private readonly int _maxRows;
    // timeoutSeconds: prevents a bad LLM-generated DAX query (e.g., accidental CROSSJOIN) from hanging Power BI Desktop.
    private readonly int _timeoutSeconds;
    // maxExecutions: 3 is a hard guardrail to prevent infinite self-correction loops from burning tokens
    private readonly int _maxExecutions;

    // Optional UI/logging callback (daxQuery, succeeded, result) so this tool stays free of Console.WriteLine.
    private readonly Action<string, bool, string>? _onDaxExecuted;

    public int ExecutionCount { get; private set; }
    public string? LastSuccessfulDax { get; private set; }

   
    public DaxQueryTool(
        PowerBiMCPSession mcp,
        int maxRows = 30,
        int timeoutSeconds = 15,
        int maxExecutions = 3,
        Action<string, bool, string>? onDaxExecuted = null)
    {
        _mcp = mcp;
        _maxRows = maxRows;
        _timeoutSeconds = timeoutSeconds;
        _maxExecutions = maxExecutions;
        _onDaxExecuted = onDaxExecuted;
    }

    /// <summary>
    /// Wraps RunDaxQueryAsync as an AIFunction that can be registered in ChatOptions.Tools.
    /// </summary>
    public AIFunction AsAIFunction() => AIFunctionFactory.Create(
       RunDaxQueryAsync,
       name: "run_dax_query",
       description: $"Executes a read-only DAX EVALUATE query against the connected Power BI semantic model and returns up to {_maxRows} rows as JSON. If the DAX has an error, returns the error message so you can fix and retry.");

    private async Task<string> RunDaxQueryAsync(
        [Description("A valid DAX query starting with EVALUATE (or DEFINE ... EVALUATE).")] string daxQuery)
    {
        // Hard iteration guardrail: prevents an infinite self-correction loop from burning tokens.
        if (ExecutionCount >= _maxExecutions)
        {
            return $"GUARDRAIL: Maximum DAX execution limit ({_maxExecutions}) reached. Stop retrying and explain the issue to the user.";
        }

        ExecutionCount++;

        // Give the C# cancellation token a 5-second buffer beyond Power BI's own timeoutSeconds
        // so Power BI has a chance to return a clean timeout error first.
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(_timeoutSeconds + 5));

        try
        {
            // Only the read-only "Execute" operation is exposed; mutating MCP operations are unreachable.
            string rawResponse = await _mcp.CallOperationAsync(
                toolName: "dax_query_operations",
                operation: "Execute",
                extraParameters: new Dictionary<string, object?>
                {
                    ["query"] = daxQuery,
                    ["maxRows"] = _maxRows,
                    ["timeoutSeconds"] = _timeoutSeconds
                },
                cancellationToken: cts.Token);

            // Power BI MCP returns DAX syntax/model errors inside the JSON payload rather than throwing.
            bool succeeded = !IsErrorResponse(rawResponse);
            if (succeeded)
            {
                LastSuccessfulDax = daxQuery;
            }

            // Cap character length as a second safety net so large JSON payloads never flood the context window.
            string compactResult = TruncateForContext(rawResponse, maxChars: 4000);
            _onDaxExecuted?.Invoke(daxQuery, succeeded, compactResult);

            // Key agentic pattern: return errors as text instead of throwing an exception.
            // This lets the LLM read the exact Power BI error and self-correct on the next turn.
            return succeeded
                ? compactResult
                : $"DAX ERROR (attempt {ExecutionCount}/{_maxExecutions}): {compactResult}\nFix the DAX syntax or column/table names based on the schema and try again.";
        }
        catch (OperationCanceledException)
        {
            string msg = $"DAX ERROR: Query timed out after {_timeoutSeconds}s. Simplify the DAX query.";
            _onDaxExecuted?.Invoke(daxQuery, false, msg);
            return msg;
        }
    }

    private static bool IsErrorResponse(string rawResponse)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawResponse);
            var root = doc.RootElement;

            if (root.TryGetProperty("success", out var successProp) &&
                successProp.ValueKind == JsonValueKind.False)
                return true;

            if (root.TryGetProperty("error", out var errorProp) &&
                errorProp.ValueKind != JsonValueKind.Null)
                return true;
        }
        catch (JsonException)
        {
            // Non-JSON responses from MCP error paths are treated as errors.
            return rawResponse.Contains("error", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static string TruncateForContext(string text, int maxChars) =>
        text.Length <= maxChars
            ? text
            : text[..maxChars] + "\n... [truncated to protect token budget]";
}