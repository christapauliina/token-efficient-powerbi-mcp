using System.Text;

namespace PowerBiAgent.Core;

public sealed record ModelSnapshot(
    string ModelName,
    string ConnectionName,
    DateTimeOffset ExtractedAt,
    IReadOnlyList<TableInfo> Tables,
    IReadOnlyList<MeasureInfo> Measures,
    IReadOnlyList<RelationshipInfo> Relationships)
{
    /// <summary>
    /// Renders a token-efficient text summary of the semantic model for LLM prompts,
    /// omitting Power BI auto-generated hidden date tables and unnecessary metadata.
    /// </summary>
    public string ToCompactPrompt()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Model: {ModelName}");
        sb.AppendLine("Tables:");
        foreach (var table in Tables.Where(t => !IsAutoDateTable(t.Name)))
        {
            string hiddenTag = table.IsHidden ? ", hidden" : "";
            sb.AppendLine($"- {table.Name} ({table.StorageMode}{hiddenTag}):");
            foreach (var col in table.Columns.Where(c => !c.IsHidden))
            {
                string summary = !string.IsNullOrWhiteSpace(col.SummarizeBy) && col.SummarizeBy != "None"
                    ? $", default: {col.SummarizeBy}"
                    : "";
                sb.AppendLine($"    {col.Name} ({col.DataType}{summary})");
            }
        }
        if (Measures.Count > 0)
        {
            sb.AppendLine("Measures:");
            foreach (var m in Measures.Where(m => !m.IsHidden))
            {
                string expr = string.IsNullOrWhiteSpace(m.Expression) ? "" : $" = {m.Expression}";
                sb.AppendLine($"- {m.TableName}[{m.Name}]{expr}");
            }
        }
        if (Relationships.Count > 0)
        {
            sb.AppendLine("Relationships:");
            foreach (var r in Relationships)
            {
                string active = r.IsActive ? "active" : "INACTIVE";
                sb.AppendLine($"- {r.FromTable}[{r.FromColumn}] ({r.FromCardinality}) -> {r.ToTable}[{r.ToColumn}] ({r.ToCardinality}) [{r.CrossFilteringBehavior}, {active}]");
            }
        }
        return sb.ToString().TrimEnd();
    }
    private static bool IsAutoDateTable(string name) =>
        name.StartsWith("LocalDateTable_", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("DateTableTemplate_", StringComparison.OrdinalIgnoreCase);
}


public sealed record TableInfo(
    string Name,
    string StorageMode,
    bool IsHidden,
    string? Description,
    IReadOnlyList<ColumnInfo> Columns);
public sealed record ColumnInfo(
    string Name,
    string DataType,
    string? SummarizeBy,
    bool IsHidden,
    string? Description);
public sealed record MeasureInfo(
    string TableName,
    string Name,
    string? Expression,
    bool IsHidden,
    string? Description);
public sealed record RelationshipInfo(
    string Name,
    string FromTable,
    string FromColumn,
    string FromCardinality,
    string ToTable,
    string ToColumn,
    string ToCardinality,
    string CrossFilteringBehavior,
    bool IsActive);