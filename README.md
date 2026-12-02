# Folio — FinanceChatbot

Advanced bilingual **rule-based** ASP.NET Core 8 / EF Core / SQL Server chatbot. No LLM, machine learning, embeddings, vector database, paid AI API or runtime internet request. Existing UI, branding, administration and port 5102 are preserved.

## Run

Install .NET 8 SDK and SQL Server, open this folder in VS Code and run:

```powershell
dotnet restore
dotnet build
dotnet run
```

Chat: http://localhost:5102 · Admin: http://localhost:5102/admin. The original PC has a private .NET 8 runtime under %LOCALAPPDATA%\Chatbots\dotnet; its launch profile sets DOTNET_ROOT/DOTNET_ROOT_X64. Remove those overrides on a standard .NET 8 installation. The second PC already has a working profile and SQL instance .\SQLEXPRESS2025. Its project is D:\Chatbots\FinanceChatbot; see its RUN-ON-THIS-PC.md. SQL data survives restarts; start the application with dotnet run after signing in. No Node.js, SSH, Tailscale or first-PC connection is required to run the installed second-PC app.

The dedicated database is FinanceChatbotDB. Store ConnectionStrings:Default and Admin:PasswordHash in ASP.NET User Secrets (UserSecretsId FinanceChatbot-local-v1). Prefer Windows authentication. The private admin password file is %LOCALAPPDATA%\Chatbots\FinanceChatbot\admin-password.txt. Never commit secrets, cookies, real histories or SQL backups. scripts/Reset-AdminPassword.ps1 rotates credentials.

## Knowledge and behavior

424 canonical runtime intents (426 stored intent records), 271 bilingual intents, 697 primary Q&As and **5207 normalized unique questions/alternatives** (2482 English, 2725 Arabic). Sources: 72; keywords: 768; synonyms: 343; rules: 271. Specialist legacy coverage is not fully translated.

Source selection, attribution, licensing and rejected datasets are documented in [UPGRADE-REPORT.md](UPGRADE-REPORT.md), [DATA-LICENSE.md](DATA-LICENSE.md), [ADVANCED-DATA-SOURCES.md](ADVANCED-DATA-SOURCES.md) and Data/comprehensive-provenance.json. Source URLs are stored with answers. Selected external definitions/exercises and original bilingual guidance were curated; no entire unreviewed dataset was blindly loaded.

Matching uses Unicode/Arabic normalization, basic stemming, longest-phrase synonyms, exact/phrase/keyword matching, inverse-frequency weighted token coverage/precision, Damerau-Levenshtein typo tolerance, conditional profiles, purpose routing, context qualifiers, ambiguity rejection and multiple-request detection. Matching thresholds are SQL BotSettings matching.minimum (0.78) and matching.margin (0.055). Confidence is a rule score, not a factual probability. Numeric prompts ask only for unrecognized/missing supported slots; unknown/ambiguous questions safely clarify and are recorded for review.

Calculators: simple/compound interest, monthly saving totals, 50/30/20 allocation, budget surplus, fixed-rate loan installments, debt payoff duration, investment growth with month-end contributions, inflation purchasing power, percentages, discounts and saving-goal duration. Examples:

- Calculate simple interest on $5,000 at 4% for 3 years.
- If I save $200 every month, how much will I have after two years?
- My monthly salary is $1,000. How should I budget it?
- calculate investment growth principal 1000 rate 5% monthly 100 for 24 months
- ساعدني اعمل ميزانية → ديون → لا

Follow up with How does it work?, اعطيني مثال, بالانجليزي, or What about 5%? where applicable. Cancel/reset clears pending context; a clear new topic replaces it. Formulas/slots/decision trees/GPA scales live in SQL RuleDefinitions JSON. Example grading scales are configurable and not an institutional promise. All finance models state assumptions, with no live market data or personal investment selection.

## Import and schema

Original tables: Categories, Intents, Keywords, Questions, AlternativeQuestions, Responses, DataSources, ChatSessions, ChatHistory, UnansweredQuestions and BotSettings. Advanced tables: RuleDefinitions, PhraseSynonyms, ConversationStates, KnowledgeImports. User histories remain private and per-session state is persisted in SQL.

Data/knowledge.json is the original first-run seed; Data/advanced-knowledge.json is the versioned reviewed additive corpus. Existing Q&As/history are retained. New alternatives are normalized/deduplicated; managed rules, synonyms and settings update on a new import version. Existing legacy duplicates are preserved in storage and collapsed for counting/matching. Back up first.

```powershell
# Optional database-only creation: adjust -S for your local instance.
sqlcmd -S . -E -C -i scripts/Create-Database.sql
# Validate/deduplicate a reviewed JSON artifact into a NEW file/version:
node scripts/prepare-import.mjs reviewed.json prepared.json my-import-v1
# Stop the active app before a rebuild/import:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Import-Knowledge.ps1 -File prepared.json
# Or reapply the shipped corpus; an applied version is skipped:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Import-Knowledge.ps1
```

The preparation tool validates structure and duplicates, not factual truth or legal rights. Review facts, source URLs, licenses and scope before importing. Preserve original third-party attribution and applicable noncommercial/share-alike terms. No database drop or RESTORE REPLACE is used.

## Verification

Node.js 20+ is needed only for the development checks (Node 24 used). With the app running:

```powershell
node scripts/smoke.mjs
node scripts/evaluate.mjs
$env:CHATBOT_FIXTURE='/tests/challenge.json'
$env:CHATBOT_REPORT='challenge.json'
node scripts/evaluate.mjs
$env:CHATBOT_FIXTURE='/tests/safety.json'
$env:CHATBOT_REPORT='safety.json'
node scripts/evaluate.mjs
node scripts/audit-knowledge.mjs
```

Baseline 70.03% → comprehensive regression 100% (307/307); 380 total turns across 341 distinct questions, with all supported calculation value checks passing. First-pass additional results (90.48%) are preserved before challenge-based fixes. These are authored regression/one-pass samples, not an externally human-graded blind benchmark. Tests never send expected labels or values to runtime matching. See tests/*-results.json, tests/upgrade-summary.json and [UPGRADE-REPORT.md](UPGRADE-REPORT.md) for scoring, actual timings and remaining limits.

The public smoke test verifies CRUD, immediate knowledge edits, source attribution, session ownership, authentication, foreign-origin rejection, unknown review and cleanup of only its temporary records. Protected admin APIs also expose /rules, /synonyms and /knowledge-metrics. Existing administration and source attribution remain functional.
