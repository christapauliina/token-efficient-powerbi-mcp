using Microsoft.Extensions.AI;
using PowerBiAgent.Cli;
using PowerBiAgent.Core;
using PowerBiAgent.Workflows;

Console.WriteLine("Connecting to Power BI Modeling MCP...");

// Start the local Power BI Modeling MCP server once and reuse it for the whole session.
// `await using` ensures the background MCP process is cleanly shut down on exit.
await using var mcp = await PowerBiMCPSession.ConnectAsync();

// Connect to the open Power BI Desktop report and cache its pruned schema in memory 
var extractor = new SchemaExtractor(mcp);
ModelSnapshot snapshot = await extractor.ConnectAndExtractAsync();


// Initialize LLM client (uses FAST_MODEL if set in .env, otherwise falls back to MODEL)
// and wire up available CLI commands.
IChatClient fastClient = ClientFactory.CreateFastClient();

var askDataCommand = new NaturalLanguageQueryCommand(new NaturalLanguageQueryWorkflow(fastClient, mcp, maxIterations: 3));
bool verbose = true;
ConsolePrinter.PrintConnectionSummary(snapshot);

// Main interactive menu loop. New workflow phases plug in here as additional cases.
while (true)
{
    ConsolePrinter.PrintMainMenu(verbose);
    Console.Write("> ");
    string? choice = Console.ReadLine()?.Trim().ToLowerInvariant();
    switch (choice)
    {
        case "1":
            // 1: Natural Language -> Verified DAX (read-only, self-correcting)
            await askDataCommand.RunAsync(snapshot, verbose);
            break;
        case "r":
            // Re-extract the semantic model schema on demand (0 LLM tokens)
            snapshot = await extractor.ExtractCurrentModelAsync(snapshot.ModelName, snapshot.ConnectionName);
            ConsolePrinter.PrintConnectionSummary(snapshot);
            break;
        case "v":
            // Toggle detailed console traces (executed DAX, raw results, reasoning)
            verbose = !verbose;
            Console.WriteLine($"Verbose output: {(verbose ? "ON" : "OFF")}\n");
            break;
        case "q":
            Console.WriteLine("Goodbye!");
            return;
        default:
            Console.WriteLine("Unknown option. Choose 1, r, v, or q.\n");
            break;
    }
}