using DotNetEnv;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
namespace PowerBiAgent.Core;

/// <summary>
/// Manages the lifecycle of the local Power BI Modeling MCP server process
/// and provides direct C# tool invocation (0 LLM tokens).
/// </summary>
public sealed class PowerBiMCPSession : IAsyncDisposable
{
    private readonly McpClient _mcpClient;
    private PowerBiMCPSession(McpClient mcpClient)
    {
        _mcpClient = mcpClient;
    }

    /// <summary>
    /// Connects to the Power BI Modeling MCP server.
    /// </summary>
    public static async Task<PowerBiMCPSession> ConnectAsync(CancellationToken cancellationToken = default)
    {
        Env.TraversePath().Load();
        string? mcpPath = Environment.GetEnvironmentVariable("POWERBI_MCP_PATH");

        if (string.IsNullOrWhiteSpace(mcpPath))
        {
            throw new InvalidOperationException(
                "Missing required environment variable: POWERBI_MCP_PATH. Check your .env file.");
        }
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "PowerBiMcp",
            Command = mcpPath,
            Arguments = ["--start"]
        });

        // Start the MCP server process and establish the protocol handshake.
        McpClient mcpClient = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
        return new PowerBiMCPSession(mcpClient); 
    }

    /// <summary>
    /// Calls a Power BI Modeling MCP tool directly from C# (0 LLM tokens)
    /// using the server's required { "request": { "operation": ... } } envelope.
    /// </summary>
    /// <param name="toolName">The MCP tool name (e.g., "connection_operations", "dax_query_operations").</param>
    /// <param name="operation">The operation to execute within the tool (e.g., "ListLocalInstances", "Execute").</param>
    /// <param name="extraParameters">Optional operation-specific parameters merged into the request object.</param>
    /// <param name="cancellationToken">Optional cancellation token for timeouts or user cancellation.</param>
    /// <returns>The raw text/JSON payload returned by the MCP server.</returns>
    public async Task<string> CallOperationAsync(
        string toolName,
        string operation,
        Dictionary<string, object?>? extraParameters = null,
        CancellationToken cancellationToken = default)
    {
        var request = new Dictionary<string, object?> { ["operation"] = operation };
        // Merge any operation-specific parameters (e.g., query, maxRows, connectionString).
        if (extraParameters is not null)
        {
            foreach (var kvp in extraParameters)
            {
                request[kvp.Key] = kvp.Value;
            }
        }

        // Power BI Modeling MCP expects all arguments wrapped under a top-level "request" key.
        var result = await _mcpClient.CallToolAsync(
            toolName,
            new Dictionary<string, object?> { ["request"] = request },
            cancellationToken: cancellationToken);

        // Extract both plain text blocks (metadata ops) and embedded CSV resources (DAX ops).
        var parts = new List<string>();
        foreach (var block in result.Content)
        {
            if (block is TextContentBlock textBlock && !string.IsNullOrWhiteSpace(textBlock.Text))
            {
                parts.Add(textBlock.Text);
            }
            else if (block is EmbeddedResourceBlock { Resource: TextResourceContents textResource }
                     && !string.IsNullOrWhiteSpace(textResource.Text))
            {
                parts.Add(textResource.Text);
            }
        }
        if (parts.Count > 0)
            return string.Join("\n", parts);
        if (result.StructuredContent is not null)
            return result.StructuredContent.Value.GetRawText();
        return System.Text.Json.JsonSerializer.Serialize(result);
    }

    /// <summary>
    /// Closes the connection to the Power BI Modeling MCP server.
    /// </summary>
    public ValueTask DisposeAsync() => _mcpClient.DisposeAsync();

}
