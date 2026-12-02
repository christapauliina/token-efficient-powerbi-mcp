using PowerBiAgent.Core;
using PowerBiAgent.Workflows;
namespace PowerBiAgent.Cli;

/// <summary>
/// Centralizes all console formatting (colors, DAX traces, reasoning, and token summaries)
/// so workflow and command logic stay clean and readable.
/// </summary>
public static class ConsolePrinter
{
    public static void PrintConnectionSummary(ModelSnapshot snapshot)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"Connected to: {snapshot.ModelName}");
        Console.ResetColor();
        Console.WriteLine($"Tables: {snapshot.Tables.Count} | Measures: {snapshot.Measures.Count} | Relationships: {snapshot.Relationships.Count} (Extracted at {snapshot.ExtractedAt:HH:mm:ss}, 0 LLM tokens)\n");
    }
    public static void PrintMainMenu(bool verbose)
    {
        Console.WriteLine("Select an action:");
        Console.WriteLine("  [1] Ask data (Natural Language -> DAX)");
        Console.WriteLine("  [r] Refresh model schema");
        Console.WriteLine($"  [v] Toggle verbose output (currently: {(verbose ? "ON" : "OFF")})");
        Console.WriteLine("  [q] Quit\n");
    }
    public static void PrintDaxExecution(string dax, bool succeeded, string result, bool verbose)
    {
        if (!verbose) return;
        Console.ForegroundColor = succeeded ? ConsoleColor.DarkGreen : ConsoleColor.DarkYellow;
        Console.WriteLine($"\n[DAX {(succeeded ? "OK" : "RETRY")}]\n{dax}");
        Console.ForegroundColor = ConsoleColor.DarkGray;
        string preview = result.Length > 300 ? result[..300] + "..." : result;
        Console.WriteLine($"[Result]: {preview}");
        Console.ResetColor();
    }
    public static void PrintQueryResult(QueryResult result, bool verbose)
    {
        if (verbose && result.ReasoningTraces.Count > 0)
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            foreach (string trace in result.ReasoningTraces)
            {
                Console.WriteLine($"\n[Reasoning]\n{trace}");
            }
            Console.ResetColor();
        }
        Console.WriteLine($"\n{result.Answer}\n");
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine(
            $"--- DAX calls: {result.DaxAttempts} | Tokens: {result.Usage.TotalTokens:N0} " +
            $"(In: {result.Usage.InputTokens:N0}, Out: {result.Usage.OutputTokens:N0}, Reasoning: {result.Usage.ReasoningTokens:N0}) ---\n");
        Console.ResetColor();
    }
}
