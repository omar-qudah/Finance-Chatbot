# Delivery verification

Verified locally on 2026-12-01 (Asia/Amman).

- dotnet restore and dotnet build: succeeded, zero warnings, zero errors.
- SQL Server: dedicated FinanceChatbotDB online, 384 seeded Q&A entries verified.
- node scripts/smoke.mjs: **26 checks passed**.
- Covered: database connectivity, English and Arabic data, sourced exact answers, normalization, typo tolerance, Arabic intent rules, fallback logging, session ownership, persisted history, category filtering, admin authentication, source-backed content creation/edit/delete, immediate effect of knowledge edits, review state, linked-category deletion protection, clear-chat cascades and logout.
- Finance also tested current-rate requests to verify that no live value is invented.
- Browser: rendered chat, English/Arabic conversations, source links, Arabic RTL controls, mobile layout, authenticated admin screens, statistics, intent/keyword editor, unanswered review panel and logout.
- Browser console: no errors on chat or admin pages.
- Dependency audit: no known vulnerable NuGet packages reported with the installed sources.
- Normalized question uniqueness, source references and nonempty substantive answers validated for all seed entries.
- Source URLs were fetched successfully when imported, with source-specific licensing recorded.

All temporary knowledge/category/intent test records were removed. A few demonstration conversations may remain. This is a local functional verification, not a production penetration test or a claim of full Arabic translation coverage.
