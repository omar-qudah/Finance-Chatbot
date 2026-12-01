# Verification — 2026-12-02

.NET build: zero warnings/errors. Original database row IDs and BINARY_CHECKSUM aggregates were snapshotted before upgrade and verified unchanged afterward across ten original tables, including questions, responses and histories. Additive schema and import transaction preserved original data. UI assets and localhost port 5102 are unchanged.

Regression: 132/132, knowledge intents 100%, calculation values 100%, rejection 100%. Additional one-pass: 40/40. See public JSON reports for timestamps, fixture SHA-256, category breakdowns, failures and graph-only timing. The endpoint receives only IDs, text and language, never expected labels or numeric answers.

Public API smoke: 26 checks passed, including session ownership, unauthorized admin access, foreign-origin rejection, dynamic CRUD/edit matching, history persistence, source attribution, fallback review and deletion of only smoke-created rows.

Counting uses normalized unique expressions per language. Actual SQL metrics: {"intents":370,"bilingualIntents":215,"questions":585,"uniqueExpressions":{"en":2076,"ar":2273},"totalUniqueExpressions":4349,"sources":69}. Original duplicates are preserved in storage and collapsed in runtime/counting; newly imported duplicates are skipped.

The main suite was used during debugging; the additional authored suite was frozen and run once without engine tuning. Neither is an independent population benchmark. Unknown and unrelated cases are scored correct only for an allowed rejection intent with confidence zero and no numeric result. Numeric checks require the expected calculation intent and computed values within max(0.0001, |expected|×10^-7). Context checks require the correct intent, context flag and requested explanation/language.

Public results contain authored questions only, with no real user history or secrets.

Second-PC deployment passed the same regression and additional fixtures, public API smoke checks, and conversation-state persistence across a full application stop/start. SQL Express is Automatic. No Windows reboot was performed. All original remote records and all original-PC data were verified by private snapshots; public tests/deployment-results.json includes only aggregate evidence.
