# Tenant isolation verification

**Result — verified on two order reads and the replenishment service. Platform-wide isolation remains open.**

## HTTP and SQL Server

`tests/eMarket.IntegrationTests/BackendSqlTests.Http.cs` runs Kestrel on a loopback ephemeral port, real password verification, real bearer middleware, the application rate limiter, Auth and Order endpoint groups, and a migrated disposable database. External hosted workers are excluded. Two owners, two businesses, two branches and two separate order records are persisted. Orders are minimal records, without fulfillment or financial history.

|Owner A request|Expected result|Decision|
|---|---|---|
|List A without bearer|401|Authentication required|
|List A with bearer|200|Permitted context|
|Read A order under A|200|Positive ownership control|
|Read B order under A|404|Persisted object checked separately|
|List B with X-Business-Id A|403|Header cannot take precedence over route|
|Refresh from other origin then listed origin|403 then 200|Cookie origin filter|
|Logout using earlier cookie then retry A|204 then 401|Session family revoked|
|Next throttled refresh|429|Four-request fixture limit|

The test asserts status codes. It does not compare every list item or use a browser cookie jar. See API IDs 136 and 140, Common/Authorization/AuthorizationExtensions.cs 46–109 and Application/Sales/Orders/Queries/GetBusinessOrderById/GetBusinessOrderByIdHandler.cs 28–51.

## Service and role boundary

`BackendSqlTests.cs` method TwoBusinesses_MembershipAndBranchScopeAreBothRequired uses the real planner and BusinessAuthorization with injected principals. Both owners can plan their own branch. A foreign branch inside A yields KeyNotFoundException. A nonmember presenting Seller, StoreManager, DeliveryDriver or Customer receives UnauthorizedAccessException for B. Admin and SuperAdmin pass this service by design. This is a role simulation at the service boundary. HTTP login above uses Seller. Other SQL and endpoint tests are indexed in [test cases](TEST_CASES.csv).

## Remaining isolation gate

For each resource in the [matrix](BACKEND_PERMISSION_MATRIX.md), pair two populated tenants and verify list contents, exact read, update, mutation rollback and export. Exercise member removal, plan downgrade, reassigned branch, mismatched body and query, per-customer address and cart, assigned driver, notification subscription, media, lots, purchase orders, payouts and refunds. Verify admin actions against an auditable actor and purpose. Do not extrapolate these read tests to writes.
