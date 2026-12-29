# eMarket Authorization

This package uses two authorization levels:

1. Global roles: `SuperAdmin`, `Admin`, `Seller`, `Customer`, `DeliveryDriver`, `StoreManager`.
2. Business permissions: permissions are evaluated against the active business membership and its `BusinessRole`.

## Global role rules

| Area | Endpoint | Permission / rule | Roles |
|---|---|---|---|
| Auth | POST /api/auth/register | Public | Anonymous |
| Auth | POST /api/auth/login | Public | Anonymous |
| Auth | POST /api/auth/forgot-password | Public | Anonymous |
| Auth | POST /api/auth/reset-password | Public | Anonymous |
| Auth | POST /api/auth/change-password | Authenticated | Any |
| Business | POST /api/businesses | Business.Create | Seller, Admin, SuperAdmin |
| Business | POST /api/businesses/{id}/select | Authenticated business selection | Seller, StoreManager, Admin, SuperAdmin |
| Business | GET /api/businesses/my | Authenticated | Any authenticated user |
| Cart | GET /api/cart | Cart.View | Customer |
| Cart | POST /api/cart/items | Cart.Manage | Customer |
| Cart | DELETE /api/cart/items/{productId} | Cart.Manage | Customer |
| Cart | DELETE /api/cart | Cart.Manage | Customer |
| Orders | POST /api/orders | Orders.Create/checkout | Customer |
| Orders | GET /api/orders | Orders.View (own orders) | Customer |
| Orders | GET /api/orders/{id} | Orders.View (own order) | Customer |
| Orders | PATCH /api/orders/{id}/pay | Payment/Order payment | Customer |
| Orders | PATCH /api/orders/{id}/processing | Orders.Manage | Seller, StoreManager, Admin, SuperAdmin |
| Orders | PATCH /api/orders/{id}/ship | Orders.Manage | Seller, StoreManager, Admin, SuperAdmin |
| Orders | PATCH /api/orders/{id}/deliver | Orders.Deliver | Seller, StoreManager, DeliveryDriver, Admin, SuperAdmin |
| Orders | PATCH /api/orders/{id}/cancel | Orders.Cancel | Customer, Seller, StoreManager, Admin, SuperAdmin |
| Payments | POST /api/payments/orders/{orderId} | Payment processing | Customer |
| Payments | POST /api/payments/webhook | Provider callback; no user role | Payment provider only |
| Subscriptions | POST /api/subscriptions | Subscriptions.Create | Customer |
| Subscriptions | GET /api/subscriptions | Subscriptions.View (own) | Customer |
| Subscriptions | GET /api/subscriptions/{id} | Subscriptions.View (own) | Customer |
| Subscriptions | PUT /api/subscriptions/{id} | Subscriptions.Update (own) | Customer |
| Subscriptions | POST /api/subscriptions/{id}/skip | Subscriptions.Skip (own) | Customer |
| Subscriptions | POST /api/subscriptions/{id}/cancel | Subscriptions.Cancel (own) | Customer |
| Subscriptions | POST /api/subscriptions/{id}/generate-order | System/admin operation | Admin, SuperAdmin |
| Admin | GET /api/admin/dashboard | Admin.Dashboard.View | Admin, SuperAdmin |

## Business permission matrix

| Business role | Main permissions |
|---|---|
| Owner | Full business/product/category/order/payment management |
| Manager | Business update/member management; product create/update/activate/stock; category create/update/activate; order management; payment view |
| InventoryManager | Business view; product view/stock; category view |
| Cashier | Business/product view; order management; payment view/manage |
| DeliveryManager | Business view; order view/deliver |
| Accountant | Business/order/payment view |
| Employee | Business/product/category view |

## Business-scoped endpoints

For endpoints using `RequireBusinessPermission`, a valid route businessId takes precedence over X-Business-Id and then the selected business claim. After context resolution Admin and SuperAdmin bypass this filter’s membership check. Other endpoints can check the current user, role or persisted resource inside a handler.

## Order ownership

Orders persist BusinessId. Checkout groups items by business. GetBusinessOrderByIdHandler compares the loaded order’s business to the authorized route and returns NotFound on mismatch. This is distinct from checking access to that route. See [executed cases](docs/Completion/TENANT_ISOLATION_VERIFICATION.md) and the [route matrix](docs/Completion/BACKEND_PERMISSION_MATRIX.md) for coverage limits.
