# Pazora | Remediation sequence

Estimates are engineering person-days, excluding partner approval, recruitment and elapsed pilot duration. Order indicates dependencies. A release owner must verify the criteria on the actual deployment. Findings refer to the [audit register](PAZORA_FULL_SYSTEM_AUDIT.md).

## Changes already made on local audit branches

|Commit|Scope|Evidence and residual work|
|---|---|---|
|Backend 022d1aa, R1|Require a positive best baseline before claiming a relative gain. No changes to Nutrition, forecast model or stockout reconstruction.|Three newly failing tie cases passed after the fix, exact 5% improvement accepted. All 11 gate tests green. Check eligibility with a real seller fixture before rollout.|
|Backend e356b06, R8|Add two reference checks for Domain and Application.|Both discovered and passed. These check compiled dependencies only.|
|Web 55bf694, R4|Compatible npm lockfile updates only. No forced major migration.|Audit from ten affected packages to one. Clean build and route smoke passed. Verify Node 22 and authenticated flows.|

No branch was pushed or merged. Review each commit separately. If a release needs to roll back an eligibility change, suspend affected order execution pending a reviewed fix. Do not relax validation. Never roll back merchant data merely to revert code.

## P0 · Before private merchant transactions

|Work / owner|Depends on|Effort|Acceptance and regression|
|---|---|---:|---|
|Baseline CI and release artifact, platform|Review local commits, trusted build runner|1–3|Unmodified Dockerfile build, Node 22 clean install, named tests including SQL and architecture, versioned replay artifact, staged health check. Fail visibly on skipped test projects.|
|R3 workbook dependency, web and security|Supported distribution, licensing and report owner|2–5|Document advisory reachability. Approve provenance and compatible release or reviewed replacement. Golden workbook tests for Turkish text, amounts, negative adjustments, dates and empty exports. Retain export functionality.|
|R2 provisioning reliability, payments team|Provider lookup and idempotency contract, business-state owner|5–10|Choose persisted pending state or transactional outbox within existing boundaries. Stable operation key, bounded retry, reconciliation after uncertain acknowledgement and manual recovery. Restart at enqueue, delivery, provider success and local save. Verify no duplicate seller and consistent permissions. Do not blindly repeat external calls.|
|Identity and tenant proof, backend and QA|Approved role/resource matrix and session policy|6–12|Resolve every endpoint group to an allowed principal and owner. Test isolated tenants, branch staff, mixed roles, stale memberships, resets, revocation, simultaneous refresh, cookie origin and throttling. Assert denied operations leave state unchanged.|
|Financial lifecycle, finance and QA|Provider sandbox, ledger policy, provisioning|8–15|Approve, fail, delay and retry each checkout type. Compare item totals, collection, commission, partial refunds, payout and bank statement to smallest currency unit. Require exactly one durable state transition per economic event.|
|Inventory races and recovery, backend|Disposable two-replica staging, stock rules|4–8|Test last unit, expiration versus callback, cancel versus ship, partial receipt and duplicate write-off. Reconcile physical lots, reservations and ledger after forced restart.|
|Restore, rollback and observability, platform|Deployable image and approved RPO/RTO|4–8|Restore anonymized backup onto isolated instance, rehearse migration and compatible rollback, measure outage and data loss, verify alert routing and redaction.|
|Core browser journeys, QA|Seed users, branches and payment test doubles|5–10|Registration through order tracking, seller onboarding through receipt, and admin review through refund. Assert loading, empty, error, success, refresh and keyboard behavior on both viewports.|

## P1 · Before scale or decision-assisted purchasing

|Work|Depends on|Effort|Acceptance and regression|
|---|---|---:|---|
|R5 truthful backtest display|Business-day, closeout, missingness and returns definitions|3–6|Expose coverage and target. Withhold a demand-accuracy claim for absent or censored dates. Explicit zero remains a valid observation. Compare API and seller panel on identical calendars.|
|R7 lock explanation|Agreed copy and current validation threshold|1–2|Explain minimum 35 complete days and which selectable windows qualify. Verify 28 days locked and 56 still gated by evidence, capacity and scope.|
|R6 scaling and plans|Representative fixtures, traffic trace and latency objectives|4–8|Publish command counts, SQL plans, lock waits and p95/p99 at staged loads. Batch only measured hot reads. Compare order totals and ownership before and after.|
|R9/R10 documentation and diagnostics|Role policy and logging conventions|1–2|Reconcile case variants and historical claims, remove console metadata, keep generic token errors. Check case-folded filenames and captured logs.|
|Bundle and maintainability|Performance budget, product analytics|2–5|Profile route startup before splitting report libraries. Track lint and compiler warnings, preserve export and payment behavior.|

## Product and research decisions

* **Operations owner** — define carrier integration versus internal dispatch, delivery proof, redelivery, return authorization, merchant disputes and customer support. These determine scope and cannot be safely inferred from a role enum. Estimate only after workflow ownership and service levels are agreed.
* **Data owner** — obtain merchant data rights, product-key mapping, source clocks, price/promotion history, lot dispositions and closeout reconciliation. Allow 5–10 engineering days for ingestion checks after data access.
* **Research lead** — preregister the cost, coverage and service-level criteria in the [innovation assessment](../Research/PAZORA_INNOVATION_ASSESSMENT.md). Allow 10–20 engineering days for benchmark, ablation and uncertainty analysis after data clearance. Keep existing engines separate. Freeze test cohorts, report deferrals and use a powered prospective trial before making claims.

**Exit rule.** Close P0 and applicable P1 gates with reproducible artifacts and named reviewers. A merchant pilot needs a defined fallback and support path. General availability requires measured scale, financial controls, recovery and full operational coverage.
