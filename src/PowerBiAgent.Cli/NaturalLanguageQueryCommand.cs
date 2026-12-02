using PowerBiAgent.Core;
using PowerBiAgent.Workflows;
using System;
using System.Collections.Generic;
using System.Text;

namespace PowerBiAgent.Cli;

public sealed class NaturalLanguageQueryCommand
{
    private readonly NaturalLanguageQueryWorkflow _workflow;
    public NaturalLanguageQueryCommand(NaturalLanguageQueryWorkflow workflow)
    {
        _workflow = workflow;
    }
    public async Task RunAsync(ModelSnapshot snapshot, bool verbose)
    {
        Console.WriteLine("\nAsk questions about your Power BI data. Type 'q' or 'back' to return to menu.\n");
        while (true)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write("Ask Power BI > ");
            Console.ResetColor();
            string? question = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(question)) continue;
            if (question.Equals("q", StringComparison.OrdinalIgnoreCase) ||
                question.Equals("back", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine();
                return;
            }
            QueryResult result = await _workflow.AskAsync(
                question,
                snapshot,
                onDaxExecuted: (dax, ok, raw) => ConsolePrinter.PrintDaxExecution(dax, ok, raw, verbose));
            ConsolePrinter.PrintQueryResult(result, verbose);
        }
    }
}

