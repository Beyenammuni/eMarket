# Backend test evidence • 29 December 2026

Tested code through 02dfb81 on Linux, SDK 10.0.112, Release net10.0. The final rebuild, publish and test chain exited 0. [Every TRX result](TEST_CASES.csv) records the assembly, case name, outcome and duration. Counts are discovered test cases, including parameterized inputs.

|Check|Result|
|---|---|
|Solution rebuild|0 errors, 98 warnings, 34.02 seconds|
|API publish|Succeeded to /tmp/backend-release, no deployment|
|Unit|446 passed, 0 failed, 0 skipped, 4 s|
|Integration|31 passed, 0 failed, 0 skipped, 42 s|
|Architecture|2 passed, 0 failed, 0 skipped, 69 ms|
|Total|479 passed, 0 failed, 0 skipped|
|NuGet|Exit 0, nine projects, no vulnerable packages reported with transitive dependencies from api.nuget.org. Same dependency graph throughout final test-only and role changes.|

Use an isolated SQL Server 2022 Developer instance only. Set EMARKET_TEST_SQLSERVER through an ephemeral secret. The fixtures create databases and some lifecycle tests migrate down and up. Never target a shared or production server. The local container was stopped after testing. Restore dependencies before the following commands.

```sh
dotnet build eMarket.slnx -c Release --no-restore -t:Rebuild
dotnet publish src/eMarket.Api -c Release --no-restore --no-build -o /tmp/backend-release
dotnet test eMarket.slnx -c Release --no-build --logger 'trx;LogFileName=complete.trx'
dotnet list eMarket.slnx package --vulnerable --include-transitive
```

## What was actually exercised

* BackendSqlTests introduces 11 cases inside the 31. Rotation_OneWinner_ReplayClosesFamilyOnly_LogoutEndsAccess covers bad password, token hash, parallel refresh, replay, independent login, stale cookie logout, role withdrawal and downgraded refresh. CookieOriginPolicy has four inputs. HTTP and planner role results are in [tenant evidence](TENANT_ISOLATION_VERIFICATION.md).
* Provisioning_SurvivesRestart_CompetingWorkersAndLostResponse creates new hosts and scopes around committed SQL work and two competing polls with a fake provider. A lost response advances the retry timestamp manually. Both cases require one create, at most one lookup, one role, active business and cleared job. No OS kill or provider network was tested.
* Checkout_VerifiedOnly_ReplayDoesNotDuplicateRevenue_RefundKeyIsUnique uses SQL plus a mock gateway and injected verification evidence. Wrong token, basket, amount and unverified response fail. Replaying success leaves one revenue row. Stale failure raises concurrency error. A repeated partial refund key fails with SQL 2601 or 2627. It does not prove money returned or prevention of aggregate excess across distinct keys.
* LastUnit_TwoConcurrentReservations_OnlyOneCommit uses distinct EF contexts and one available unit. The suite includes SQL migrations, cancellation/FEFO restoration, write-off request uniqueness, product availability, branch planning, retail unit tests and layer references. These overlap the totals above.
* Local equivalents ran for build, test and package listing. No remote CI, container release proof, browser tests, Iyzico Sandbox, provider settlement, production load or merchant experiment is claimed.

## Failures and diagnostics

An early auth setup lacked required provider configuration. Inert test settings corrected fixture startup. Two forecast interval assertions failed when the helper discarded explicit zero days. The fixture now preserves zeros and the assertions remain. SQL payment setup initially shared one owned Money object across EF owners and was corrected to construct each value separately. The expanded tenant test initially referenced the wrong Business namespace and compiled after using Entities.Business. All were rerun. The final runner warned that it overwrote the earlier three TRX files. The CSV reflects the last run.

The [compiler log inventory](BUILD_WARNINGS.txt) contains all 98 warning occurrences. The earlier build had 102. Comparison by path, code, text and multiplicity after removing line and column shifts found zero new diagnostics. Existing warnings were not suppressed. This comparison cannot detect a warning moved within a file with identical text.
