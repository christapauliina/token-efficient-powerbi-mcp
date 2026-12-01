# token-efficient-powerbi-mcp

**Token-efficient agentic workflow for Power BI (.NET 10)**

A modular .NET agent that queries, audits and safely evolves Power BI semantic models (`.pbix`) through the **Power BI Modeling MCP** server. It is built with production principles: read-only by default, verifiable numbers, hard cost caps, and measured token usage.

> **Headline result (Phase 1 target):** the naive MCP approach used **95,544 tokens** for one question on `Penguins.pbix`. This project measures the optimized agent against that baseline. 

## Why

Handing an LLM the raw MCP tool list is expensive, noisy and risky. This project follows one rule: **code does what code can do; the LLM only reasons.**

| Principle | How it is enforced |
|---|---|
| **Read-only by default** | A C# wrapper blocks write calls. It does not rely on the system prompt. |
| **No hallucinated numbers + transparency** | Numbers come only from real DAX executions. The executed DAX is always shown (audit trail). |
| **Cost and loop caps** | Hard-coded `MaxIterations` and token budget (`BudgetGuard`). |
| **Deterministic first** | Schema extraction, rule checks and baselines run in C# with 0 tokens. |
| **Light evals** | Golden questions measure correctness and token usage after every change. |

## Architecture

```mermaid
flowchart LR
    U[User / CLI] --> W[Workflows]
    W --> T[Tools: thin AIFunction facades]
    W --> C[Core]
    C --> S[SchemaExtractor -> ModelSnapshot]
    C --> B[UsageTracker + BudgetGuard]
    C --> F[IChatClient factory / model tiering]
    T --> M[McpClient]
    M --> P[Power BI Modeling MCP]
    P --> PBI[(Semantic model .pbix)]
```

## Phases

Each phase builds on the same core without rewrites.

| Phase | Workflow | Mode | Status |
|---|---|---|---|
| 0 | **Foundation**: McpClient, Schema Extractor, UsageTracker, BudgetGuard, model tiering | Read | Planned |
| 1 | **Natural language → verified DAX** with self-correction loop (max 3 attempts, max 30 rows) | Read | Planned |
| 2 | **Model health & relationship audit**: C# rules (0 tokens) + LLM analyst (1–2 calls), `AuditReport` | Read | Planned |
| 3 | **BI guideline compliance** (policy grounding / light RAG, rubric-based) | Read | Planned |
| 4 | **Safe refactoring**: Plan → Baseline → Approve (HITL) → Execute → Verify (regression) | Write + HITL | Planned |
| 5 | **Performance tuning**: Performance Auditor → DAX Optimizer → Benchmark Verifier | Multi-agent | Planned |

### Phase 0 — Foundation
- `McpClient` connection to Power BI Modeling MCP.
- **Deterministic Schema Extractor**: tables, columns, measures and relationships fetched in C# (0 tokens) and pruned into a compact `ModelSnapshot`.
- **Telemetry & Budget Guard**: tokens, iterations and estimated cost per run.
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

Same question, same model (`Penguins.pbix`):

| Approach | Input tokens | Output tokens | Total | LLM calls | Correct |
|---|---|---|---|---|---|
| Naive MCP (raw tool list) | — | — | **95,544** | — | — |
| Optimized agent (this repo) | — | — | _TBD_ | _TBD_ | _TBD_ |

## Project structure

```text
token-efficient-powerbi-mcp/
├── README.md
├── .env.example                 # ENDPOINT, API_KEY, MODEL, POWERBI_MCP_PATH
├── PowerBiAgent.sln
├── samples/
│   ├── Penguins.pbix
│   └── company-bi-guidelines.md
├── src/
│   ├── PowerBiAgent.Core/       # McpClient, SchemaExtractor, UsageTracker, BudgetGuard, ClientFactory
│   ├── PowerBiAgent.Tools/      # Thin AIFunction wrappers (DaxQueryTool, later WriteTools + HITL)
│   ├── PowerBiAgent.Workflows/
│   │   ├── NaturalLanguageQuery/
│   │   ├── SchemaAudit/
│   │   ├── GuidelineCompliance/
│   │   ├── SafeRefactoring/
│   │   └── PerformanceTuning/
│   └── PowerBiAgent.Cli/        # Menu-driven console UI
└── tests/
    └── PowerBiAgent.Tests/      # Unit tests + golden NL→DAX evals
```

## Getting started


Requirements: .NET 10 SDK, Power BI Desktop with the Power BI Modeling MCP, an LLM endpoint.

## Concepts you will learn here
Context hydration · Payload pruning · MCP as an integration layer · Tool Facade pattern · Deterministic verifier & self-correction loop · Iteration/token guardrails · Hybrid rule engine + LLM · Structured outputs · Policy grounding · Human-in-the-loop · Automated regression verification · Multi-agent specialization.

## Roadmap
- [ ] Phase 0 Foundation
- [ ] Phase 1 NL → verified DAX + benchmark
- [ ] Phase 2 Model audit
- [ ] Phase 3 Guideline compliance
- [ ] Phase 4 Safe refactoring
- [ ] Phase 5 Performance tuning

## License
MIT
