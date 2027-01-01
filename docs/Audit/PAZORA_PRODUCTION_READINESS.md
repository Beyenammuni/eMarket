# Pazora | Production release decision

**NOT READY · 45/100 evidence score · No-go for real merchant money or stock.** A controlled engineering environment with synthetic data is appropriate. Reassess after the gates below. A score measures verification maturity and does not measure the probability of a safe launch.

## Scoring

Five equally weighted domains. Assign the highest fully supported stage from 0 (no evidence), 5 (implementation and design only), 10 (repeatable local checks for meaningful paths), 15 (representative integrated staging validation including failures), 20 (operational evidence at target conditions including recovery). Each domain has a ceiling of 20. The sum divided by 100 gives the percentage. No credit for historical CI badges alone. A blocking gate overrides any score.

|Domain|Points|Positive evidence|Ceiling and release gate|
|---|---:|---|---|
|Security and isolation|10|Selected endpoint denials, package scans, identity flow trace|Incomplete tenant and session matrix, R3 unresolved. Require signed authorization and dependency review.|
|Commerce and financial integrity|10|Order, refund, commission and subscription domain tests. SQL payment lookups and FEFO rollback.|No complete sandbox checkout-to-bank evidence. R2 provisioning recovery unresolved.|
|Reliability and operations|10|Migration suite, unpaid order restoration and health wiring. Local Release publish and offline image.|Stock Docker job not passed here. Require rollback, backup restore, worker restart and observability evidence.|
|Scale and concurrency|5|Filtered indexes, scoped queries and explicit transactions. SQL functional checks only.|No representative workload, replica, contention or query-plan results. R6.|
|User journeys and decision support|10|Frontend build and route smoke, research regression tests, local R1 patch.|No authenticated E2E, delivery completion or merchant outcome study. R5/R7.|
|Total|45|10 + 10 + 10 + 5 + 10|No domain has representative staging evidence.|

## Release gates and test matrix

Read [findings and verification](PAZORA_FULL_SYSTEM_AUDIT.md) for exact source anchors and [actual cases](tests.csv) for individual results. “Open” means evidence is required. It does not imply an observed compromise.

|Gate|Evidence in hand|Required to close|
|---|---|---|
|Identity lifecycle|Password hashing, token checks, refresh digest and rotation path traced|Verify expired JWT, logout, account disablement, password reset, concurrent refresh and family policy against real middleware and isolated DB. Validate secure cookie behavior in deployed origin topology.|
|Tenant and RBAC|12 non-SQL integration cases across order, directory, nutrition, inventory and replenishment|For every mapping resolve group defaults and handler ownership. Run positive and denied cases for anonymous, customer, same/other seller, branch staff, driver, admin and super-admin. Verify no unauthorized state changes, including exports.|
|Browser and API controls|Program.cs:60–110,165–197 has CORS, headers, limiter and auth pipeline. Web uses credentialed requests and localStorage.|Verify credentialed origin policy, cookie request protections, TLS, proxy forwarding, key rotation and browser CSP at deployed frontend. Exercise per-user and per-origin limits across replicas. Review browser token persistence and log retention.|
|Input, output, uploads and data|Validation behavior and EF LINQ paths sampled. No general guarantees from those samples.|Review direct endpoints, parameterization and storage policies. Test malformed, oversized and duplicate imports, encoded output, private media access, content validation, redacted errors and secret management.|
|Dependencies|No current NuGet advisory returned. npm audit still reports one high.|Resolve R3 or record accountable risk disposition with evidence. Re-run under CI Node 22.|
|Payment and ledger|Domain checks and SQL lookups. Order flow retrieves provider state.|Sandbox B2C, B2B and plan callbacks, provider authentication and replay semantics, invalid amounts, delayed confirmations, duplicate requests, partial refunds, failed compensation and bank reconciliation. Require one economic effect per accepted operation.|
|Stock and consistency|Eight SQL tests, including branch filtering and write-off uniqueness.|Run two replicas with simultaneous checkout, cancellation, expiration, receipt and lot adjustment. Assert quantity conservation, nonnegative sellable stock, one effect per key and no double restoration.|
|Provisioning and worker durability|In-process queue and scheduled polling identified.|R2. Restart during each external side effect. Verify retry bounds, dead-letter ownership and reconciliation without double registration.|
|Deployment and recovery|Release build and publish passed. Dockerfile:15 standard restore failed with TLS trust error. An equivalent temporary offline build used host-restored packages, bind-mounted source, combined restore and publish, and the original runtime stage. Image 4b15024cab7a used UID 1654. Network-disabled runtime listed ASP.NET Core 10.0.16.|This did not start the configured service. Temporary attempts included an empty local feed, NuGet network failures and BuildKit invalid argument errors. Obtain unchanged CI Docker build, readiness through ingress, forward migration, tested compatible rollback and point-in-time restore with measured recovery objectives.|
|Frontend and accessibility|78 signed-out observations, production JS built, warnings documented.|Run [workflow matrix](PAZORA_FEATURE_COMPLETENESS_MATRIX.md) with authenticated fixtures, keyboard and screen reader, network errors, translated lock reasons and explicit role switching.|
|Retail and pilot|Gate and replay tests, CLI scenarios. No measured merchant lift.|R5/R7 and shadow evaluation. Human approval and provenance required for any order. No autonomous orders or public waste claims based on this evidence.|

## Scale assessment

The current modular service and SQL Server can support an instrumented pilot design. There is no measured store capacity. Avoid committing to thousands of branches without evidence. I/Persistence/Configurations/AI/Retail/MerchantDailySalesObservationConfiguration.cs:41–46 defines unique record and filtered product/variant day indexes plus a business/branch/date/completeness index. These are plausible access paths. SQL integration tests show query translation and lifecycle behavior, not plan quality.

The planner materializes histories before taking the top 100 for evaluation (L/AI/DecisionEngine/MerchantReplenishmentPlanningService.cs:73–130,268–284). Its order path re-reads multiple facts per selection inside serializable work (:523–615). A/Endpoints/Inventory/MerchantReplenishmentEndpoints.cs:61–64 caps selections at 20. Cart line reads also grow with input. Check catalog pagination, reports, history and settlement exports for bounded reads. Trace the number of statements, logical reads, actual plans, lock waits, deadlocks, memory and job lag. Expensive reports and stock mutations have different freshness requirements.

Proposed stages are 10, 100 and 1,000 synthetic stores with realistic SKU skew, branch counts, promotions and event bursts. Derive traffic and p95/p99 budgets from merchant pilots before declaring pass. Compare one versus two replicas. Track cache hit rate and stale prices before adding caching. Keep stock, permissions and payment state authoritative. Validate notification fanout and scheduler ownership across replicas. Bound queries and batch reads before considering partitions or new services.

A/Program.cs:143–145,199–205 wires database readiness and liveness. Establish alerting on failed payments, unreconciled settlements, inventory drift and stale jobs with trace-to-order correlation and no sensitive fields. Require documented API compatibility, migration sequencing and version deprecation because clients and server ship separately. No new infrastructure was introduced.
