# Folio — FinanceChatbot

Independent bilingual ASP.NET Core 8 / EF Core / SQL Server chatbot. Strictly rule-based: no LLMs, machine learning, AI APIs or runtime internet requests. Existing chat/admin UI and localhost port are preserved.

Open this project in VS Code and run:

```powershell
dotnet restore
dotnet build
dotnet run
```

Chat: http://localhost:5102 · Admin: http://localhost:5102/admin

Install .NET 8 SDK and SQL Server on a new PC. The launch profile on the original PC points DOTNET_ROOT and DOTNET_ROOT_X64 to its private runtime under %LOCALAPPDATA%\Chatbots\dotnet; remove those two overrides when using a standard .NET 8 installation. The deployed second PC already has its own working profile. SQL must run before starting the app. Data and conversation context persist in SQL Server across application and computer restarts; the application itself is started with dotnet run.

## Local configuration and access

The dedicated database is **FinanceChatbotDB** on **DESKTOP-GC7KBML**. The current Windows identity authenticates to SQL Server. No SQL password is needed or included. ConnectionStrings:Default and Admin:PasswordHash live in ASP.NET User Secrets, outside this project, at %APPDATA%\Microsoft\UserSecrets\FinanceChatbot-local-v1\secrets.json.

Your unique administrator password is in **%LOCALAPPDATA%\Chatbots\FinanceChatbot\admin-password.txt**. Open it locally to sign in. The server stores a PBKDF2-SHA256 hash (210,000 iterations) rather than a plaintext admin password. Run scripts/Reset-AdminPassword.ps1 to rotate it, then restart the app. User Secrets are local development storage, not a production secret vault.

To configure another local SQL instance, set a connection string with database FinanceChatbotDB using dotnet user-secrets set "ConnectionStrings:Default" "<your connection string>". Prefer Integrated Security; if using SQL authentication, enter the password only in local secrets, never in frontend code or Git. The server verifies the database name before initializing it. TrustServerCertificate=True is configured for this local SQL certificate.


## Knowledge and provenance

The verified upgraded database contains **370 distinct intent records**, **215 intents with both Arabic and English answers**, and **4349 unique question/alternative expressions** (2076 English, 2273 Arabic). These are normalized unique expressions, not raw repeated rows. Existing data is retained. The new reviewed bilingual core has 205 concepts; not every legacy specialist concept has an Arabic translation.

Data/knowledge.json is the original first-run seed. Data/advanced-knowledge.json is the reviewed versioned additive upgrade, containing real source URLs, attribution, licenses, Arabic translations, Jordanian expressions, synonyms, conditional profiles, dynamic formulas and decision trees. Data/advanced-manifest.json records source retrieval hashes and final corpus metrics. Sources include OpenStax textbooks, the U.S. Consumer Financial Protection Bureau and consumer.gov. Author-written Arabic translations and explanatory paraphrases are identified in source attribution; no scraped personal data is imported. See DATA-LICENSE.md and ADVANCED-DATA-SOURCES.md before reuse, especially noncommercial/share-alike requirements. Code licensing does not override dataset licensing.

New schema tables RuleDefinitions, PhraseSynonyms, ConversationStates and KnowledgeImports are created only if missing. An import version is applied once in one SQL transaction. Questions, answers, categories, sessions and existing history are not deleted or overwritten. New alternatives are deduplicated globally per language using normalization. Managed advanced rules/synonyms/settings update on a new import version. Existing duplicate legacy rows are retained to preserve records, but collapse during runtime matching and corpus counting. Back up before upgrading; no RESTORE REPLACE or database drop is used.

## Deterministic matching and context

1. Unicode, Arabic digits, diacritics, tatweel, alif/ya/ta-marbuta and common article prefixes are normalized. Longest-phrase synonym replacement handles English/Arabic terms and Jordanian expressions.
2. Database-configured boundary and live-data rules reject unsupported requests. Greetings, help, cancel, language switches and follow-up examples are explicit rules.
3. Explicit calculation triggers and decision choices are evaluated before knowledge matching. Calculations extract validated named slots; missing values prompt for clarification. A decision-tree choice wins over a standalone glossary definition while that tree is active.
4. Knowledge scoring uses inverse-document-frequency token weights, 68% coverage and 32% precision, limited Damerau-Levenshtein typo tolerance, generic-keyword penalties, optional required/excluded conditions and regex intent profiles. Threshold 0.78 and a 0.055 competing-score margin reject weak/ambiguous matches. Exact ties favor the explicitly named canonical intent. Match confidence is a rule score, not a statistical probability.
5. SQL-backed context stores the last intent, decision node and calculator slots per owned session. Ask for an example, switch language, or change an input. New clear topics replace pending context; cancel clears it. Suggestions remain sourced from the domain.

Runtime reads SQL knowledge dynamically, including administrator edits. Conversation state is independent for each session. No test labels or expected answers are supplied to the engine. Safe arithmetic uses a closed parser with finite-number/range limits; no eval, script execution or arbitrary code is accepted. Regex execution has a time limit.

## Demonstration

- “شو يعني ميزانية للمصاري” / “Explain diversification”
- “شو هي الميزانية؟” → “اعطيني مثال” → “بالانجليزي”
- “calculate simple interest principal 1000 at 5% for 2 years” → “what if at 8% instead”
- “احسب خصم سعر ٢٠٠ بنسبة ١٥%”
- “calculate loan payment principal 12000 rate 12% for 12 months”
- “ساعدني اعمل ميزانية” → “ديون” → “لا”

Calculators: simple/compound interest, fixed-rate amortizing loan payments, cash surplus/deficit, discounts and savings duration. The financial guide branches into budgeting, emergency saving and debt education. Finance formulas state assumptions and exclude unprovided fees, taxes and changing rates. They compute from the supplied numbers rather than returning a fixed stored example. Unknown, ambiguous and unrelated questions receive a safe fallback or clarification, not a guessed fact. Coverage remains finite.

## Verification

```powershell
node scripts/smoke.mjs
node scripts/evaluate.mjs
$env:CHATBOT_FIXTURE='/tests/holdout.json'
$env:CHATBOT_REPORT='holdout.json'
node scripts/evaluate.mjs
```

Node 18+ is required only for tests, not to run the chatbot. Test login reads the private local admin-password file; CHATBOT_ADMIN_PASSWORD and CHATBOT_BASE_URL may override it. Expected labels, numeric tolerances and fixtures are public in tests/. The authenticated evaluation endpoint executes the same engine with isolated in-memory conversations and does not insert test histories into SQL. The smoke test separately verifies the public chat API, SQL history, session isolation, authorization, input normalization, CRUD, immediate admin-edit visibility and cleanup of only its own temporary rows.

Measured results on 2026-12-02 (Amman): **132/132 (100%)** on the regression suite; **40/40 (100%)** on the additional one-pass suite; combined **172/172 (100.00%)**. Regression knowledge-intent accuracy 100%; calculation value checks 100%; rejection checks 100%. 121/132 regression turns and 30/40 additional turns were not stored verbatim after normalization. See tests/evaluation-results.json, tests/holdout-results.json and VERIFICATION.md for actual failures and methodology.

The regression fixtures were reused while debugging. The additional 40-case suite was run after engine freeze without tuning against its results. These small authored test sets are not an external blind benchmark or a promise of universal accuracy.  Latencies in reports measure matching with the graph loaded once; they exclude HTTP, graph loading and SQL persistence.

## Administration and privacy

Original question/answer/alternative, category, intent/keyword, source, unanswered-review, settings and statistics administration is retained. Protected /api/admin/rules, /synonyms and /knowledge-metrics expose the advanced data. Existing CRUD changes are read dynamically. Anonymous histories belong to a random HttpOnly same-site cookie; guessing session IDs grants no access. Admin uses a PBKDF2 hash, an HttpOnly four-hour cookie, same-origin AJAX checks and rate limits. Static UI renders text safely. Clearing a conversation deletes that owned conversation and associated state/unanswered records. Other histories remain local until deleted. Do not publish private SQL exports, cookies or secrets.

The two apps use separate databases, secrets and ports and can run together. Local HTTP is intended for localhost development. .gitignore excludes build outputs, logs, local test output, secrets and passwords. Public test results contain only authored fixture text and aggregate database counts. No database backup, real chat history or credential belongs in Git.
