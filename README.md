# Folio — FinanceChatbot

Independent ASP.NET Core 8 / C# / EF Core / SQL Server rule-based chatbot. Open this folder in VS Code, open its terminal, and run:

```powershell
dotnet run
```

Chat: http://localhost:5102 · Administration: http://localhost:5102/admin

This machine has a private .NET 8 SDK/runtime installed at %LOCALAPPDATA%\Chatbots\dotnet. The launch profile sets DOTNET_ROOT and DOTNET_ROOT_X64 for the .NET 8 apphost; the standard dotnet SDK can build and launch it. No administrator-level system installation was required. For a different computer, install the .NET 8 SDK normally and update/remove that machine-specific DOTNET_ROOT and DOTNET_ROOT_X64 values in Properties/launchSettings.json.

## Local configuration and access

The dedicated database is **FinanceChatbotDB** on **DESKTOP-GC7KBML**. The current Windows identity authenticates to SQL Server. No SQL password is needed or included. ConnectionStrings:Default and Admin:PasswordHash live in ASP.NET User Secrets, outside this project, at %APPDATA%\Microsoft\UserSecrets\FinanceChatbot-local-v1\secrets.json.

Your unique administrator password is in **%LOCALAPPDATA%\Chatbots\FinanceChatbot\admin-password.txt**. Open it locally to sign in. The server stores a PBKDF2-SHA256 hash (210,000 iterations) rather than a plaintext admin password. Run scripts/Reset-AdminPassword.ps1 to rotate it, then restart the app. User Secrets are local development storage, not a production secret vault.

To configure another local SQL instance, set a connection string with database FinanceChatbotDB using dotnet user-secrets set "ConnectionStrings:Default" "<your connection string>". Prefer Integrated Security; if using SQL authentication, enter the password only in local secrets, never in frontend code or Git. The server verifies the database name before initializing it. TrustServerCertificate=True is configured for this local SQL certificate.

## Architecture and schema

The ASP.NET Core application serves static HTML/CSS/JavaScript and JSON Web API routes. Bootstrap and jQuery are vendored locally; jQuery AJAX calls the same-origin API. No AI SDK, external AI service, API key, CDN runtime dependency, or paid service is used.

Models.cs defines Categories → Intents → Questions; Keywords belong to Intents; AlternativeQuestions belong to Questions; Responses have a one-to-one relationship to Questions and refer to DataSources. ChatSessions own ChatHistory and UnansweredQuestions. BotSettings stores fallback and freshness notices in English and Arabic. Foreign keys and indexes protect these relationships. Question language + normalized text is unique, source URLs are unique, and session history is indexed.

On first run EF Core EnsureCreated creates only the named dedicated database, its tables, foreign keys and indexes. The seed is inserted in a transaction only if the knowledge base is empty. Subsequent runs preserve administrator edits. No unrelated database is altered and no database is dropped. EnsureCreated is appropriate for this initial schema; use a deliberate EF migration/baseline strategy for future schema changes rather than deleting a populated database. Back up the named database with SQL Server tools before changing schema.

## Knowledge and matching

The initial dataset contains **384 Q&A entries: 322 English and 62 Arabic**, with categories, intent phrases, alternative questions, responses and source attribution. English coverage is larger. Arabic covers selected foundational concepts and practical questions; it does not claim to translate every English definition. Translation counterparts are intentional language variants, not repeated filler. Source records were checked on 2026-12-01. See DATA-LICENSE.md before GitHub publication or commercial reuse.

Data/knowledge.json is used only for first-run seeding. At runtime the engine reads questions, alternatives, intent keywords, responses and sources dynamically from SQL Server; editing the JSON after seeding does not override live data. Use the administrator interface for changes.

Matching normalizes Unicode, case, punctuation, Arabic diacritics/tatweel and common alif/ya variants. Exact questions and alternatives score 1. Otherwise the engine compares significant tokens and intent phrases, applies limited Levenshtein spelling tolerance, ranks weighted coverage/precision, and rejects scores below 0.72 or close competing intents. Confidence is a rule-match score, not a calibrated probability of correctness. Arabic is auto-detected when present. Category filtering is optional. Follow-up suggestions come from the matched category. No answer is invented for an unknown or ambiguous question: the fallback and a review record are stored in SQL Server. Finance current-price/rate requests are routed to a database-configured freshness notice; there is no live market feed. Worked calculations state their assumptions.

## Privacy and administration

Anonymous history belongs to a random HttpOnly same-site browser cookie. Other browsers cannot read or delete it by guessing a session ID. Clear chat permanently deletes the selected session, its messages and its linked unanswered records. Conversation records otherwise remain in this local database until deleted; do not enter sensitive personal information unnecessarily. The admin dashboard shows aggregate statistics and reviewable unanswered text.

Admin APIs require an HttpOnly authentication cookie, with a four-hour lifetime. Mutating APIs require a same-origin XMLHttpRequest header and reject foreign origins. Login and chat are rate limited. Text is rendered using text nodes to prevent HTML injection. Delete actions confirm in the UI; categories/intents still in use cannot be deleted. Source links must be HTTPS.

The dashboard supports question/answer/alternative CRUD, English and Arabic entries, category CRUD, intent and keyword CRUD, source registration, unanswered review, editable fallback/freshness messages, and statistics. Local HTTP endpoints are intended for this computer. Use HTTPS and production secret management before external deployment.

## Exact commands

```powershell
dotnet restore
dotnet build
dotnet run
# In another terminal while the app runs:
node scripts/smoke.mjs
# Rotate admin credentials, then restart:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Reset-AdminPassword.ps1
```

The other chatbot is independent and uses port 5101. Both can run simultaneously. Startup errors appear in the terminal; confirm SQL Server is running and the secret connection string names the dedicated database. This folder can be published to GitHub after reviewing DATA-LICENSE.md; .gitignore excludes local logs, outputs and secret-like files. No Git repository is automatically initialized and no remote publication is performed.

The optional black-box smoke test uses Node.js 18 or later (Node.js 24 was used for delivery). See VERIFICATION.md for results. KnowledgeStore.cs uses separate table reads to avoid large SQL join memory grants on this shared server.
