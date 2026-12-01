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
    /// Lists the available tools in the Power BI Modeling MCP server.
    /// </summary>
    /// <returns>A list of available tools.</returns>
    public Task<IList<McpClientTool>> ListToolsAsync() =>
       _mcpClient.ListToolsAsync().AsTask();

    /// <summary>
    /// Calls a tool in the Power BI Modeling MCP server.
    /// </summary>
    /// <param name="toolName">The name of the tool to call.</param>
    /// <param name="arguments">The arguments for the tool.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result of the tool call.</returns>
    public Task<CallToolResult> CallToolAsync(
        string toolName,
        IReadOnlyDictionary<string, object?>? arguments = null,
        CancellationToken cancellationToken = default) =>
        _mcpClient.CallToolAsync(toolName, arguments, cancellationToken: cancellationToken).AsTask();

    /// <summary>
    /// Closes the connection to the Power BI Modeling MCP server.
    /// </summary>
    public ValueTask DisposeAsync() => _mcpClient.DisposeAsync();

}
