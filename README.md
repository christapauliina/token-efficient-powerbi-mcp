# token-efficient-powerbi-mcp

**Token-efficient agentic workflow for Power BI (.NET 10)**

A modular .NET agent that queries, audits and safely evolves Power BI semantic models (`.pbix`) through the **Power BI Modeling MCP** server. It is built with production principles: read-only by default, verifiable numbers, hard execution guardrails, and measured token usage.

> Headline result (Phase 1 measured): on Penguins.pbix, the naive Power BI MCP setup used 12,631 tokens for a plain greeting and 95,544 tokens for a single data question. This optimized architecture brings those down to 393 tokens (-96.9%) and 2,228 tokens (-97.7%, 43× fewer).

## Why

Handing an LLM the raw MCP tool list is expensive, noisy and risky. This project follows one rule: **code does what code can do; the LLM only reasons.**

| Principle | How it is enforced |
|---|---|
| **Read-only by default** | A C# wrapper blocks write calls. It does not rely on the system prompt. |
| **No hallucinated numbers + transparency** | Numbers come only from real DAX executions. The executed DAX is always shown (audit trail). |
| **Execution and payload caps** | Hard-coded iteration, row, timeout, and response-length guardrails in C#. |
| **Deterministic first** | Schema extraction, rule checks and baselines run in C# with 0 tokens. |
| **Light evals** | Golden questions measure correctness and token usage after every change. |

## Architecture

```mermaid
flowchart LR
    U[User / CLI] --> W[Workflows]
    W --> T[Tools: thin AIFunction facades]
    W --> C[Core]
    C --> S[SchemaExtractor -> ModelSnapshot]
    C --> F[IChatClient factory / model tiering]
    T --> M[McpClient]
    M --> P[Power BI Modeling MCP]
    P --> PBI[(Semantic model .pbix)]
```

## Phases

Each phase builds on the same core without rewrites.

| Phase | Workflow | Mode | Status |
|---|---|---|---|
| 0 | **Foundation**: `PowerBiMCPSession`, `SchemaExtractor`, `ModelSnapshot`, `ClientFactory` (model tiering) | Read | Done |
| 1 | **Natural language** → verified DAX with self-correction loop (max 3 attempts, max 30 rows, 15s timeout) | Read | Done |
| 2 | **Model health & relationship audit**: C# rules (0 tokens) + LLM analyst (1–2 calls), `AuditReport` | Read | Planned |
| 3 | **BI guideline compliance** (policy grounding / light RAG, rubric-based) | Read | Planned |
| 4 | **Safe refactoring**: Plan → Baseline → Approve (HITL) → Execute → Verify (regression) | Write + HITL | Planned |
| 5 | **Performance tuning**: Performance Auditor → DAX Optimizer → Benchmark Verifier | Multi-agent | Planned |

### Phase 0 — Foundation
- `McpClient` connection to Power BI Modeling MCP.
- **Deterministic Schema Extractor**: tables, columns, measures and relationships fetched in C# (0 tokens) and pruned into a compact `ModelSnapshot`.
- **Token & execution telemetry**: tracks input, output, and reasoning tokens plus DAX execution attempts per run.
- **Model tiering**: `IChatClient` factory (cheap mini model for dev, larger model for hard reasoning).

### Phase 1 — NL → Verified DAX (first release)
- Agent receives the compact `ModelSnapshot` and one thin tool: `RunDaxQuery` (read-only, row cap).
- **Self-correction loop**: DAX syntax or model errors are fed back to the agent (max 3 attempts).
- Output: answer + executed DAX + token report.

### Phase 2 — Model audit
- **Tier A (0 tokens):** bi-directional and many-to-many relationships, inactive/ambiguous paths, unhidden key columns, missing descriptions.
- **Tier B (LLM):** receives only the findings and snapshot, assesses business impact and prioritizes fixes as structured output (`GetResponseAsync<T>`).

### Phase 3 — Guideline compliance
Load a company guideline (`samples/company-bi-guidelines.md`: `Dim_`/`Fact_` naming, measure folders, required descriptions, DAX style) and get a Pass / Gaps / Suggested fix report.

### Phase 4 — Safe refactoring
Baseline DAX measures are run before the change, the exact change list requires explicit `y/n` approval, and the same queries are re-run afterwards to prove numbers did not change.

### Phase 5 — Performance tuning
Detects heavy DAX patterns (whole-table `FILTER`, needless iterators, high-cardinality columns, aggregation opportunities) and measures query times before and after optimization.

## Benchmark (Phase 1)
Measured on the same `Penguins.pbix` model against the naive Power BI MCP baseline ([Demo 08 in `ai-configuration-examples`](https://github.com/christapauliina/ai-configuration-examples/tree/master/08-AgentWithExternalMCP)). Single runs meant to illustrate the architectural difference, not formal benchmarks.
| Prompt | Naive MCP (all 21 raw tools) | Optimized Agent (Phase 1) | Savings |
|---|---:|---:|---:|
| `"Hello!"` | **12,631 tokens** | **393 tokens** (In: 352, Out: 41) | **-96.9% (32× fewer)** |
| `"What kind of data is in my Power BI report?"` | **95,544 tokens** (6 tool calls) | **2,228 tokens** (In: 1,523, Out: 705, 1 DAX call) | **-97.7% (43× fewer)** |
### Where the savings come from
1. **Zero-token schema extraction:** C# calls `connection_operations`, `table_operations`, `column_operations`, `measure_operations`, and `relationship_operations` directly via MCP and prunes the JSON into a ~65-token `ModelSnapshot`.
2. **Thin tool facade (`DaxQueryTool`):** The LLM sees one ~60-token `run_dax_query` tool instead of 21 raw MCP mega-tools (~12,500 tokens sent on every round-trip).
3. **Embedded CSV extraction:** `PowerBiMCPSession` unwraps `EmbeddedResourceBlock` responses into pure CSV instead of forwarding bulky MCP JSON metadata envelopes.
4. **Stateless by design:** Each question runs independently with clean context so input tokens stay flat across turns

## Project structure

```text
token-efficient-powerbi-mcp/
├── README.md
├── .env.example                 # ENDPOINT, API_KEY, MODEL, FAST_MODEL, POWERBI_MCP_PATH
├── PowerBiAgent.sln
├── mcp-tool-schemas.txt         # Reference dump of the 21 raw Power BI MCP schemas (6,310 lines)
├── src/
│   ├── PowerBiAgent.Core/       # ClientFactory, PowerBiMCPSession, ModelSnapshot, SchemaExtractor
│   ├── PowerBiAgent.Tools/      # Thin AIFunction facades (DaxQueryTool; later WriteTools + HITL)
│   ├── PowerBiAgent.Workflows/  # NaturalLanguageQueryWorkflow (later Audit, Compliance, Refactoring, Perf)
│   └── PowerBiAgent.Cli/        # Program.cs, ConsolePrinter.cs, NaturalLanguageQueryCommand.cs
└── tests/                       # Planned: unit tests + golden NL->DAX evals
```

## Getting started
### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Power BI Desktop](https://powerbi.microsoft.com/desktop/) with a `.pbix` report open (e.g., `Penguins.pbix`)
- [Power BI Modeling MCP server](https://github.com/microsoft/powerbi-modeling-mcp/releases)
- An Azure OpenAI / Microsoft Foundry or OpenAI-compatible v1 endpoint (`/openai/v1/`)
### Configure & run
```powershell
git clone https://github.com/christapauliina/token-efficient-powerbi-mcp.git
cd token-efficient-powerbi-mcp
copy .env.example .env   # Fill in ENDPOINT, API_KEY, MODEL, and POWERBI_MCP_PATH
```
Open your `.pbix` file in Power BI Desktop, then run:
```powershell
dotnet run --project src/PowerBiAgent.Cli
```
## Concepts you will learn here
Context hydration · Payload pruning · MCP as an integration layer · Tool Facade pattern · Deterministic verifier & self-correction loop · Iteration/timeout/row guardrails · Hybrid rule engine + LLM · Structured outputs · Policy grounding · Human-in-the-loop · Automated regression verification · Multi-agent specialization.
## Roadmap
- [x] Phase 0 Foundation (`PowerBiMCPSession`, `SchemaExtractor`, `ModelSnapshot`, `ClientFactory`)
- [x] Phase 1 NL → verified DAX + benchmark (`95,544 → 2,228 tokens`)
- [ ] Phase 2 Model audit (deterministic C# rules + LLM impact analysis)
- [ ] Phase 3 Guideline compliance
- [ ] Phase 4 Safe refactoring (HITL + `transaction_operations` rollback + regression tests)
- [ ] Phase 5 Performance tuning (Query Folding / DirectQuery / DAX before-after benchmarks)

## License
MIT
