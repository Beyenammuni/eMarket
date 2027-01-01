# Pazora backend engineering report • 29 December 2026

**NOT READY.** Backend only, Beyenammuni/eMarket. Local branch backend/production-hardening started at audit/pazora-readiness e84a33a with main at 13eaa39. No merge, push or production operations. The [prior register](../Audit/PAZORA_FULL_SYSTEM_AUDIT.md) is historical. The current assessment covers backend scope only.

## Completion score

Ten equal areas. Zero means no evidence, two an isolated component, five an implemented path with major gaps, eight meaningful integrated checks with remaining operational risks, ten verified against all stated release requirements. This is an engineering judgment about demonstrated coverage. Any P0 independently blocks launch.

|Area|Points / 10|Reason|
|---|---:|---|
|Identity and session controls|8|Actual bearer, replay, logout, origin and role withdrawal tests. Proxy, recovery and operational key lifecycle remain.|
|Tenant boundaries|5|Two businesses tested, limited route and mutation coverage.|
|Provisioning|8|Persistent dispatch and concurrency tested with provider double. Live reconciliation remains.|
|Cart and orders|5|Batched reads and server calculation, partial checkout and cancellation coverage.|
|Payments and accounting|5|Verification, ledger and refund key tested locally. External lifecycle outstanding.|
|Inventory|8|SQL contention, restoration, FEFO and write-off evidence. Full checkout races outstanding.|
|Customer, seller, admin and delivery scope|5|Broad operations and partial delivery. Missing or unproven reverse logistics.|
|Retail decisions|5|Gates and forecasts with no validated outcome loop.|
|Data and API contracts|5|SQL migrations and route inventory. Partial response schemas and load evidence.|
|Build and operations|8|All local tests and publish pass. No staged rollout or recovery drill.|
|Total|62|62% of this backend rubric. Different scope from the earlier platform score.|

## Changes and audit disposition

|Commit|Disposition|
|---|---|
|022d1aa and e356b06, inherited|R1 perfect-baseline lock and R8 dependency tests retained.|
|6512349|R10 duplicate refresh branch and console diagnostics removed. Session revocation and branch inventory conflict detection added. Broader logging review remains.|
|c56b3a7|R2 volatile queue replaced. Local persistence and competing worker tests pass. Provider and legacy recovery remain a high-impact gate.|
|d3aa98c|R6 partial. Checkout loads products with options and variants and batches businesses. Confirmation batches allocation reads. Promotion and ledger query scaling still need measurement.|
|5a98506|R5 stricter observation checks and recorded stockout exclusions. R7 minimum history guidance retained with conservative threshold. Feed verification remains. No client defaults changed.|
|6358d85|Payment status guarded against stale transitions. Order total, verified result and SQL idempotency evidence strengthened.|
|a0991c9 and eedff5e|Shared rate configuration, permission and plan metadata, HTTP ownership tests with real order rows.|
|02dfb81|Bearer validation rejects withdrawn global roles. Refresh reissues from current assignments.|
|This report|R9 corrected order authorization documentation. Historical case-sensitive documentation duplication remains. R3 and R4 belong to the separate web repository and were outside this work.|

## Authentication request flow

1. Api/Endpoints/Auth/AuthEndpoints.cs 18–68 maps the auth group and origin filters. Application/Identity/Auth/Commands/Login/LoginCommandHandler.cs 37–134 loads the account, verifies credentials and fetches global assignments. Infrastructure/Identity/PasswordHasher.cs wraps ASP.NET Identity. Passwords are verified against stored hashes.
2. JwtService signs HS256 using configured key, issuer, audience and expiry. Access tokens include user, roles and pazora_session. Business selection carries the same session. The login body contains userId, email, accessToken and roles. RefreshTokenService generates 64 random bytes, returns Base64 and persists a SHA-256 digest via the handler. The raw credential travels in pazora_refresh_token, Secure, HttpOnly, SameSite=None, path /api/auth, seven days.
3. Infrastructure/Identity/DependencyInjection.cs 400–438 and 503–522 validates issuer, audience, key and lifetime with zero skew. Bearer is normally sent in Authorization. The notification hub can read access_token from the query. Each authenticated request checks active account, unrevoked session root and claimed global roles against SQL. Membership and resource ownership remain separate.
4. RefreshTokenCommandHandler rotates in a save with RevokedAt concurrency control. Reuse or a lost rotation race closes the family, including a winner already returned. Independent sessions continue. Clients must serialize refresh. Logout can revoke from the earlier credential. Password change and reset end existing session roots. Legacy sessions require reauthentication.
5. Login, refresh and logout check the request origin against the configured list or same origin. Missing Origin is accepted only without Sec-Fetch-Site for native clients. Common/RequestLimits.cs applies process-local IP windows. Review forwarded headers and host trust before rollout.

## Workflow evidence

Customer registration, catalog, search, variants, cart, addresses, purchase, order history, cancellation and notifications have varying endpoint and test coverage. Seller onboarding, branches, catalog media, pricing, inventory, suppliers, purchasing, promotion and financial reports require multi-role acceptance. Admin business, product, user, order, refund, revenue and permission operations need populated-tenant regression. Delivery has an order transition. Complete assignment, failure handling, proof and return management were not demonstrated. No speculative endpoints were added.

Checkout uses persisted cart and product data in CreateOrderCommandHandler. OrderPaymentConfirmationService.cs 126 and 238 onward checks order sum, success, fraud clearance, provider identity and exact amounts. Browser navigation alone is insufficient. Settlement import and bank matching exist at inventory IDs 153–156. Financial sign-off depends on the [release gates and recovery procedure](PRODUCTION_BLOCKERS.md).

See [test evidence](BACKEND_TEST_EVIDENCE.md), [tenant verification](TENANT_ISOLATION_VERIFICATION.md), [API inventory](BACKEND_API_CONTRACT_INVENTORY.md), [permission matrix](BACKEND_PERMISSION_MATRIX.md) and [retail report](RETAIL_ENGINE_COMPLETION_REPORT.md). The inventory indexes registered operations and source references. It does not certify all wire formats, account boundaries or execution paths.

## File ledger

Source and test delta against e84a33a through 02dfb81. Documentation also updates AUTHORIZATION.md and adds the seven reports and two evidence files in docs/Completion.

```text
M	src/eMarket.Api/Common/Authorization/AuthorizationExtensions.cs
M	src/eMarket.Api/Common/Authorization/SellerPlanFeatureEndpointExtensions.cs
A	src/eMarket.Api/Common/RequestLimits.cs
M	src/eMarket.Api/Endpoints/Auth/AuthEndpoints.cs
M	src/eMarket.Api/Endpoints/Reports/GetMerchantDemandBacktestEndpoint.cs
M	src/eMarket.Api/Program.cs
M	src/eMarket.Api/appsettings.Production.json
M	src/eMarket.Application/AI/DecisionEngine/MerchantReplenishmentPlanningService.cs
M	src/eMarket.Application/AI/DecisionEngine/MerchantVariantDemandForecastService.cs
M	src/eMarket.Application/AI/Merchant/MerchantAiAssistant.cs
M	src/eMarket.Application/AI/Merchant/MerchantDemandBacktestEvaluator.cs
M	src/eMarket.Application/Admin/Commands/ApproveBusiness/ApproveBusinessCommandHandler.cs
M	src/eMarket.Application/Businesses/Commands/CreateBusiness/CreateBusinessCommandHandler.cs
M	src/eMarket.Application/Businesses/Commands/SelectBusiness/SelectBusinessCommandHandler.cs
M	src/eMarket.Application/Common/IRepositories/IMerchantAnalyticsRepository.cs
M	src/eMarket.Application/Common/Interfaces/ICurrentUser.cs
M	src/eMarket.Application/Common/Interfaces/IJwtService.cs
M	src/eMarket.Application/Common/Interfaces/Payments/IIyzicoSubMerchantService.cs
M	src/eMarket.Application/Common/Interfaces/Payments/ISubMerchantProvisioningQueue.cs
M	src/eMarket.Application/Identity/Auth/Commands/ChangePassword/ChangePasswordCommandHandler.cs
M	src/eMarket.Application/Identity/Auth/Commands/Login/LoginCommandHandler.cs
M	src/eMarket.Application/Identity/Auth/Commands/Logout/LogoutCommandHandler.cs
M	src/eMarket.Application/Identity/Auth/Commands/RefreshToken/RefreshTokenCommandHandler.cs
M	src/eMarket.Application/Identity/Auth/Commands/ResetPassword/ResetPasswordCommandHandler.cs
A	src/eMarket.Application/Identity/Auth/Commands/SessionRevocation.cs
M	src/eMarket.Application/Properties/AssemblyInfo.cs
M	src/eMarket.Application/Sales/Orders/Commands/CreateOrder/CreateOrderCommandHandler.cs
M	src/eMarket.Application/Sales/Payments/Services/OrderPaymentConfirmationService.cs
M	src/eMarket.Domain/Identity/Entities/RefreshToken.cs
M	src/eMarket.Infrastructure/Authentication/CurrentUser.cs
M	src/eMarket.Infrastructure/Identity/DependencyInjection.cs
M	src/eMarket.Infrastructure/Identity/Jwt/JwtService.cs
M	src/eMarket.Infrastructure/Identity/RefreshTokenConfiguration.cs
A	src/eMarket.Infrastructure/Migrations/20261229180000_AddTokenSessions.cs
A	src/eMarket.Infrastructure/Migrations/20261229190000_AddSubMerchantJobs.cs
M	src/eMarket.Infrastructure/Migrations/AppDbContextModelSnapshot.cs
M	src/eMarket.Infrastructure/Payments/Iyzico/IyzicoSubMerchantService.cs
M	src/eMarket.Infrastructure/Payments/Iyzico/SubMerchantProvisioningQueue.cs
M	src/eMarket.Infrastructure/Payments/Iyzico/SubMerchantProvisioningWorker.cs
M	src/eMarket.Infrastructure/Persistence/Configuraions/Inventory/BranchInventoryConfiguration.cs
M	src/eMarket.Infrastructure/Persistence/Configuraions/Payment/PaymentConfiguration.cs
M	src/eMarket.Infrastructure/Persistence/Repositories/MerchantAnalyticsRepository.cs
A	src/eMarket.Infrastructure/Properties/BackendTests.cs
A	tests/eMarket.IntegrationTests/BackendSqlTests.Http.cs
A	tests/eMarket.IntegrationTests/BackendSqlTests.Payment.cs
A	tests/eMarket.IntegrationTests/BackendSqlTests.Provisioning.cs
A	tests/eMarket.IntegrationTests/BackendSqlTests.cs
M	tests/eMarket.UnitTests/AI/MerchantDemandBacktestEvaluatorTests.cs
M	tests/eMarket.UnitTests/AI/MerchantDemandForecasterTests.cs
M	tests/eMarket.UnitTests/AI/MerchantProductDemandForecasterTests.cs
A	tests/eMarket.UnitTests/Payments/CheckoutVerificationTests.cs
```
