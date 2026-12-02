# Folio — Finance Rule-Based Chatbot

ASP.NET Core 8 + SQL Server. Local-only deterministic topic/purpose routing, native external QA retrieval, sourced bilingual facts, reusable comparisons, dynamic calculators and SQL conversation state. No LLM, ML, embeddings, vector database or external AI API at runtime.

**Current delivery:** purpose-v7-2026-12-02. Read [PURPOSE-UPGRADE-REPORT.md](PURPOSE-UPGRADE-REPORT.md) for the actual dataset audit, before/after results, preserved failures and limitations. [UPGRADE-REPORT.md](UPGRADE-REPORT.md) documents the previous upgrade, whose headline regression score was not general semantic accuracy.

## Run locally

Install .NET 8 SDK and SQL Server, configure the dedicated FinanceChatbotDB connection and admin password hash through ASP.NET User Secrets (FinanceChatbot-local-v1), then:

```powershell
dotnet restore
dotnet build
dotnet run
```

URL: http://localhost:5102; administration: http://localhost:5102/admin. The original machine’s launch profile points at its private .NET 8 runtime; remove DOTNET_ROOT/DOTNET_ROOT_X64 overrides on a standard installation. Never commit credentials, real chat history, keys or database backups.

Second-PC folder: **D:\Chatbots\FinanceChatbot**, local SQL instance .\SQLEXPRESS2025. That PC’s private connection/profile are already configured. SQL starts automatically; after signing in after a computer restart, run dotnet run in that folder. If its background instance is already running, use scripts\Stop-Local.ps1 first. No Node, SSH, Tailscale, internet or original-PC connection is needed to run the installed app. Windows itself was not rebooted during verification.

## Knowledge and licensing

818 primary Q&As, 4520 alternative rows, 28 structured topics and 216 bilingual purpose/comparison facts. Native external provenance links: 121. Detailed SQL counts are in tests/purpose-upgrade-summary.json. Dataset questions are grouped by source; these counts are not fabricated distinct intent counts.

Ask CFPB: 121 original official Q&As selected from 651 unique downloaded URLs; U.S. public-domain CFPB-authored content with third-party exclusions. Legal/deadline-specific and dated material excluded; U.S. terminology explicitly labeled.

The original seed, advanced corpus and valid history remain. Native datasets are English; core purpose facts support Arabic and English with Jordanian aliases. Source-specific rights differ from the code license. See [DATA-LICENSE.md](DATA-LICENSE.md), Data/licenses, Data/purpose-provenance.json and Data/previous-integration-audit.json. Restricted/rejected full datasets and source article HTML are not published.

## Data pipeline and schema

The app initializes dedicated tables without deleting existing data. Original tables and prior RuleDefinitions/PhraseSynonyms/ConversationStates/KnowledgeImports are preserved. New KnowledgeTopics/TopicAnswers separate topic from purpose, with compare.* facts. DatasetRecords link native IDs to Questions/Responses; DatasetAudits retain selection/import counts. AliasesJson stores aliases and a category name; old array aliases remain readable.

Data/knowledge.json is the original seed, Data/advanced-knowledge.json the previous additive corpus, and Data/purpose-knowledge.json the current reviewed artifact. Each version applies transactionally once. New Q&As are additive; current managed purpose/alias metadata updates on a new version. Back up the dedicated database first and stop the running app before rebuilding.

```powershell
# Development-only downloads and repeatable filtering; originals remain under ignored .local.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Download-Datasets.ps1
# Inspect selection-audit.json, source hashes, original licenses and curated.json.
# Import a separately reviewed PurposeFile with a NEW version:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Import-Purpose.ps1 -File reviewed-purpose.json
# Shipped version / repeat-import check after building:
dotnet run --no-build -- --ImportOnly true
```

Downloading/filtering does not prove factual correctness or legal rights; review before future imports. scripts/Create-Database.sql creates only the dedicated named database if missing. The original scripts/Import-Knowledge.ps1 handles the earlier advanced artifact format. There are no runtime downloads.

## Matching and examples

Two-level classification identifies the main concept and the requested purpose: definition, explanation, causes, effects, benefits, disadvantages, comparison, how-to, examples, calculation and problem solving. Follow-up is a request type with persisted context. Unsupported purposes/unknown pairs clarify. Longest specific aliases beat parent concepts; a gated lexical QA index supports normalized/unseen wording. Shared verified dimensions let comparisons reuse concept facts without storing every pair. Knowledge caching is invalidated after admin changes; selected categories and session ownership remain enforced.

- What causes inflation?
- What are the benefits of investment diversification?
- What is the difference between revenue and profit?
- How can I get out of debt?
- If I save $200 every month, how much will I have after two years?
- كيف ببلش بصندوق طوارئ صغير؟

## Tests

Node.js is needed for development checks only. With the app running:

```powershell
node scripts/smoke.mjs
node scripts/evaluate-purpose.mjs .
$env:CHATBOT_FIXTURE='/tests/user-reported.json'
node scripts/evaluate-purpose.mjs .
$env:CHATBOT_FIXTURE='/tests/purpose-transfer.json'
node scripts/evaluate-purpose.mjs .
Remove-Item Env:CHATBOT_FIXTURE
node scripts/evaluate.mjs .
node scripts/audit-knowledge.mjs
```

Current semantic diagnostic 40/40; user regressions 19/19; transfer final 48/48; first transfer 44/48; legacy raw label compatibility 290/307 with supported numeric checks at 100%. These are authored samples; final transfer is regression and no universal accuracy claim is made. See tests/*-results.json and PURPOSE-UPGRADE-REPORT.md. Private raw output is ignored under TestResults.


English exercise retrieval preserves the literal case and punctuation of supplied text/options: changing them can change the correct answer. Polite wrappers are normalized outside the exercise body; unsupported altered exercises clarify instead of reusing a potentially wrong answer.
