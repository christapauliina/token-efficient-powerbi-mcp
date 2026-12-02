using System.Text.Json;

namespace PowerBiAgent.Core;

public sealed class SchemaExtractor
{
    private readonly PowerBiMCPSession _mcp;
    // Reuses the shared MCP session managed by the caller (does not own or dispose it).
    public SchemaExtractor(PowerBiMCPSession mcp)
    {
        _mcp = mcp;
    }
    /// <summary>
    /// Discovers the first open Power BI Desktop instance, connects to it,
    /// and extracts tables, columns, measures, and relationships.
    /// </summary>
    public async Task<ModelSnapshot> ConnectAndExtractAsync(CancellationToken cancellationToken = default)
    {
        // 1. Find open Power BI Desktop instance
        string instancesJson = await _mcp.CallOperationAsync(
            "connection_operations", "ListLocalInstances", cancellationToken: cancellationToken);
        using var instancesDoc = JsonDocument.Parse(instancesJson);
        var instances = instancesDoc.RootElement.GetProperty("data");
        if (instances.GetArrayLength() == 0)
        {
            throw new InvalidOperationException(
                "No open Power BI Desktop instance found. Open a .pbix file in Power BI Desktop and try again.");
        }
        var firstInstance = instances[0];
        string connectionString = GetString(firstInstance, "connectionString")
            ?? throw new InvalidOperationException("Local instance is missing a connectionString.");
        string modelName = GetString(firstInstance, "parentWindowTitle") ?? "PowerBI Model";
        // 2. Establish MCP connection to the semantic model
        string connectJson = await _mcp.CallOperationAsync(
            "connection_operations",
            "Connect",
            new() { ["connectionString"] = connectionString },
            cancellationToken);
        using var connectDoc = JsonDocument.Parse(connectJson);
        string connectionName = connectDoc.RootElement.GetProperty("data").GetString() ?? "default";
        // 3. Extract metadata directly via MCP (0 LLM tokens)
        return await ExtractCurrentModelAsync(modelName, connectionName, cancellationToken);
    }

    /// <summary>
    /// Refreshes the ModelSnapshot from the currently connected Power BI model.
    /// </summary>
    public async Task<ModelSnapshot> ExtractCurrentModelAsync(
        string modelName,
        string connectionName,
        CancellationToken cancellationToken = default)
    {
        string tablesJson = await _mcp.CallOperationAsync("table_operations", "List", cancellationToken: cancellationToken);
        string columnsJson = await _mcp.CallOperationAsync("column_operations", "List", cancellationToken: cancellationToken);
        string measuresJson = await _mcp.CallOperationAsync("measure_operations", "List", cancellationToken: cancellationToken);
        string relationshipsJson = await _mcp.CallOperationAsync("relationship_operations", "List", cancellationToken: cancellationToken);
        var columnsByTable = ParseColumnsByTable(columnsJson);
        var tables = ParseTables(tablesJson, columnsByTable);
        var measures = ParseMeasures(measuresJson);
        var relationships = ParseRelationships(relationshipsJson);
        return new ModelSnapshot(
            ModelName: modelName,
            ConnectionName: connectionName,
            ExtractedAt: DateTimeOffset.Now,
            Tables: tables,
            Measures: measures,
            Relationships: relationships);
    }
    private static Dictionary<string, List<ColumnInfo>> ParseColumnsByTable(string json)
    {
        var result = new Dictionary<string, List<ColumnInfo>>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return result;
        foreach (var tableEntry in data.EnumerateArray())
        {
            string tableName = GetString(tableEntry, "tableName") ?? "";
            var cols = new List<ColumnInfo>();
            if (tableEntry.TryGetProperty("columns", out var colArray) && colArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in colArray.EnumerateArray())
                {
                    cols.Add(new ColumnInfo(
                        Name: GetString(c, "name") ?? "",
                        DataType: GetString(c, "dataType") ?? "Unknown",
                        SummarizeBy: GetString(c, "summarizeBy"),
                        IsHidden: GetBool(c, "isHidden"),
                        Description: GetString(c, "description")));
                }
            }
            result[tableName] = cols;
        }
        return result;
    }
    private static List<TableInfo> ParseTables(string json, Dictionary<string, List<ColumnInfo>> columnsByTable)
    {
        var tables = new List<TableInfo>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return tables;
        foreach (var t in data.EnumerateArray())
        {
            string name = GetString(t, "name") ?? "";
            tables.Add(new TableInfo(
                Name: name,
                StorageMode: GetString(t, "storageMode") ?? "Import",
                IsHidden: GetBool(t, "isHidden"),
                Description: GetString(t, "description"),
                Columns: columnsByTable.GetValueOrDefault(name) ?? []));
        }
        return tables;
    }
    private static List<MeasureInfo> ParseMeasures(string json)
    {
        var measures = new List<MeasureInfo>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return measures;
        foreach (var entry in data.EnumerateArray())
        {
            // Grouped format: { tableName, measures: [...] }
            if (entry.TryGetProperty("measures", out var measureArray) && measureArray.ValueKind == JsonValueKind.Array)
            {
                string tableName = GetString(entry, "tableName") ?? "";
                foreach (var m in measureArray.EnumerateArray())
                {
                    measures.Add(new MeasureInfo(
                        TableName: tableName,
                        Name: GetString(m, "name") ?? "",
                        Expression: GetString(m, "expression"),
                        IsHidden: GetBool(m, "isHidden"),
                        Description: GetString(m, "description")));
                }
            }
            else if (entry.TryGetProperty("name", out _))
            {
                // Flat fallback format
                measures.Add(new MeasureInfo(
                    TableName: GetString(entry, "tableName") ?? "",
                    Name: GetString(entry, "name") ?? "",
                    Expression: GetString(entry, "expression"),
                    IsHidden: GetBool(entry, "isHidden"),
                    Description: GetString(entry, "description")));
            }
        }
        return measures;
    }
    private static List<RelationshipInfo> ParseRelationships(string json)
    {
        var relationships = new List<RelationshipInfo>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return relationships;
        foreach (var r in data.EnumerateArray())
        {
            relationships.Add(new RelationshipInfo(
                Name: GetString(r, "name") ?? "",
                FromTable: GetString(r, "fromTable") ?? "",
                FromColumn: GetString(r, "fromColumn") ?? "",
                FromCardinality: GetString(r, "fromCardinality") ?? "?",
                ToTable: GetString(r, "toTable") ?? "",
                ToColumn: GetString(r, "toColumn") ?? "",
                ToCardinality: GetString(r, "toCardinality") ?? "?",
                CrossFilteringBehavior: GetString(r, "crossFilteringBehavior") ?? "OneDirection",
                IsActive: GetBool(r, "isActive", defaultValue: true)));
        }
        return relationships;
    }
    private static string? GetString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String
            ? val.GetString()
            : null;
    private static bool GetBool(JsonElement el, string prop, bool defaultValue = false) =>
        el.TryGetProperty(prop, out var val) && val.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? val.GetBoolean()
            : defaultValue;
}