# Backend permission matrix

Use the matching [contract ID](BACKEND_API_CONTRACT_INVENTORY.md) for source locations. Auth shows endpoint metadata. A blank policy does not establish public access. Inline checks also occur, for example GetSellerDashboardEndpoint.cs 31–41. Assertion denotes custom logic. Multiple roles in a single parenthesis are alternatives. Permission and plan columns include filter metadata. Inline references are source clues only.

For RequireBusinessPermission, a valid route businessId precedes X-Business-Id and the selected JWT business. Admin and SuperAdmin bypass that membership test after context resolution. Scope lists inputs or identifiers referenced in handler code, not proof of ownership. Indirect resource lookups need a check against the persisted owner. No inference of isolation from any row. [Executed checks](TENANT_ISOLATION_VERIFICATION.md). Development storage test has no explicit authorization.

|ID|Operation|Auth|Permission or inline reference|Plan|Scope clues|
|---|---|---|---|---|---|
|1|ANY /health/live|No policy metadata|—|—|Check delegated scope|
|2|ANY /health/ready|No policy metadata|—|—|Check delegated scope|
|3|POST /api/admin/users/{userId:guid}/seller-role|Authenticated, (Admin / SuperAdmin)|—|—|Check delegated scope|
|4|POST /api/cart/adaptive-plans|Authenticated, (Customer)|—|—|BusinessId, ProductId|
|5|POST /api/businesses|Authenticated|—|—|Check delegated scope|
|6|POST /api/businesses/{businessId:guid}/branches|Authenticated|Branches.Manage|Branches.Management|businessId, BusinessId, branchId|
|7|PUT /api/businesses/{businessId:guid}/branches/{branchId:guid}|Authenticated|Branches.Manage|Branches.Management|businessId, branchId, BusinessId, BranchId|
|8|PUT /api/businesses/{businessId:guid}/branches/{branchId:guid}/deactivate|Authenticated|Branches.Manage|Branches.Management|businessId, branchId|
|9|PUT /api/businesses/{businessId:guid}/branches/{branchId:guid}/activate|Authenticated|Branches.Manage|Branches.Management|businessId, branchId|
|10|POST /api/businesses/{businessId:guid}/members|Authenticated|Business.ManageMembers|—|businessId, UserId|
|11|PUT /api/businesses/{businessId:guid}/members/{userId:guid}/role|Authenticated|Business.ManageRoles|—|businessId, userId|
|12|GET /api/businesses/{businessId:guid}/members/{userId:guid}/permissions|Authenticated|—|—|businessId, userId|
|13|PUT /api/businesses/{businessId:guid}/members/{userId:guid}/permissions|Authenticated|—|—|businessId, userId|
|14|DELETE /api/businesses/{businessId:guid}/members/{userId:guid}|Authenticated|Business.ManageMembers|—|businessId, userId|
|15|PUT /api/businesses/{businessId:guid}/transfer-ownership|Authenticated|Business.TransferOwnership|—|businessId|
|16|PUT /api/businesses/{businessId:guid}|Authenticated|Business.Update|—|businessId|
|17|POST /api/businesses/{businessId:guid}/select|Authenticated|—|—|businessId|
|18|GET /api/businesses/active|Authenticated|—|—|Check delegated scope|
|19|POST /api/businesses/{businessId:guid}/suspend|Authenticated|Business.Suspend|—|businessId|
|20|POST /api/businesses/{businessId:guid}/activate|Authenticated|Business.Activate|—|businessId|
|21|PUT /api/businesses/{businessId:guid}/subscription-support|Authenticated|Business.Update|—|businessId|
|22|POST /api/businesses/{businessId:guid}/seller-plan-subscription|Authenticated|—|—|businessId|
|23|POST /api/businesses/{businessId:guid}/seller-plan-subscription/free|Authenticated|—|—|businessId|
|24|GET /api/businesses/{businessId:guid}/branches|Authenticated|Branches.View|—|businessId|
|25|GET /api/businesses/{businessId:guid}/seller-plan-subscription/current|Authenticated|Business.View|—|businessId|
|26|GET /api/businesses/{businessId:guid}/seller-plan-subscriptions|Authenticated|Business.View|—|businessId|
|27|GET /api/businesses/{businessId:guid}/activity-logs|No policy metadata|—|—|businessId|
|28|GET /api/businesses/{businessId:guid}/seller-plan-features|Authenticated|Business.View|—|businessId|
|29|GET /api/businesses/{businessId:guid}/available-members|Authenticated|Business.ManageMembers|—|businessId|
|30|GET /api/businesses/{businessId:guid}|Authenticated|Business.View|—|businessId|
|31|GET /api/businesses/my|Authenticated|—|—|Check delegated scope|
|32|GET /api/businesses/{businessId:guid}/Member|Authenticated|Business.ManageMembers|—|businessId|
|33|GET /api/seller-plans|Authenticated|—|—|Check delegated scope|
|34|GET /api/admin/revenue/summary|Authenticated|—|—|currentUser, UserId|
|35|GET /api/seller/dashboard|No policy metadata|Permissions.Business.View|—|businessId, BusinessId, currentUser, UserId|
|36|GET /api/seller/reports/advanced-sales|No policy metadata|Permissions.Business.View|—|businessId, BusinessId, currentUser, UserId|
|37|GET /api/seller/ai/insights|Authenticated|—|—|branchId, businessId|
|38|GET /api/seller/ai/demand-backtest|Authenticated|Permissions.Business.View|—|businessId, branchId, currentUser, UserId, BusinessId, ProductId|
|39|POST /api/seller/ai/chat|Authenticated|—|—|BusinessId, BranchId|
|40|GET /api/seller/inventory/surplus-opportunities|Authenticated|Permissions.Business.View|—|businessId, branchId, currentUser, UserId, BusinessId, BranchId|
|41|GET /api/seller/inventory/expiry-waste-opportunities|Authenticated|Permissions.Products.ManageStock|—|businessId, branchId, currentUser, UserId, BusinessId, ProductId, BranchId, VariantId|
|42|GET /api/seller/inventory/advanced|Authenticated|Permissions.Business.View|Inventory.AdvancedManagement|businessId, BusinessId, currentUser, UserId|
|43|POST /api/seller/inventory/lots|Authenticated|Permissions.Products.ManageStock|—|BusinessId, BranchId, ProductId, VariantId, currentUser, UserId, businessId|
|44|POST /api/seller/inventory/lots/{lotId:guid}/verify-storage|Authenticated|Permissions.Products.ManageStock|—|lotId, businessId, currentUser, UserId, BusinessId, BranchId, LotId|
|45|POST /api/seller/inventory/lots/{lotId:guid}/block|Authenticated|Permissions.Products.ManageStock|—|lotId, businessId, currentUser, UserId, BusinessId, BranchId, LotId|
|46|POST /api/seller/inventory/lots/{lotId:guid}/write-off|Authenticated|Permissions.Products.ManageStock|—|lotId, BusinessId, currentUser, UserId, businessId, BranchId, ProductId, VariantId, branchId, productId, variantId, LotId|
|47|GET /api/seller/inventory/write-offs|Authenticated|Permissions.Products.ManageStock|—|businessId, branchId, currentUser, UserId, BusinessId, BranchId, ProductId, VariantId|
|48|GET /api/seller/inventory/lots|Authenticated|Permissions.Products.ManageStock|—|businessId, branchId, currentUser, UserId, BusinessId, BranchId, ProductId, VariantId|
|49|GET /api/seller/ai/replenishment|Authenticated|—|AI.DemandForecasting|businessId, branchId, currentUser, UserId|
|50|POST /api/seller/ai/replenishment/purchase-orders|Authenticated|—|AI.DemandForecasting|businessId, BusinessId, BranchId, ProductId|
|51|GET /api/seller/ai/variant-demand-forecast|Authenticated|—|AI.DemandForecasting|businessId, branchId, currentUser, UserId|
|52|POST /api/seller/ai/retail-evidence/{businessId:guid}/imports/{dataset}|Authenticated|—|AI.DemandForecasting|businessId, branchId|
|53|POST /api/seller/producers/offers|Authenticated|Permissions.Products.ManageStock|—|BusinessId, ProductId, VariantId, currentUser, UserId, businessId|
|54|POST /api/admin/producers/offers/{offerId:guid}/verify|Authenticated|—|—|currentUser, UserId|
|55|PUT /api/seller/producers/offers/{offerId:guid}/branch-coverage|Authenticated|Permissions.Products.ManageStock|—|BusinessId, BranchId, currentUser, UserId|
|56|GET /api/seller/producers/offers|Authenticated|Permissions.Products.ManageStock|—|businessId, currentUser, UserId, BusinessId, BranchId, ProductId, VariantId|
|57|POST /api/b2b/purchase-orders|Authenticated|Permissions.Products.ManageStock|—|currentUser, UserId, BusinessId, VariantId, ProductId, BranchId|
|58|GET /api/b2b/supply-offers|Authenticated|Permissions.Products.ManageStock|—|businessId, branchId, currentUser, UserId, BusinessId, ProductId, BranchId, VariantId|
|59|GET /api/b2b/purchase-orders|Authenticated|Permissions.Products.ManageStock|—|businessId, currentUser, UserId, BusinessId, ProductId, VariantId|
|60|GET /api/b2b/purchase-orders/{purchaseOrderId:guid}/receipts|Authenticated|Permissions.Products.ManageStock|—|businessId, currentUser, UserId, BusinessId|
|61|POST /api/seller/b2b/purchase-orders/{purchaseOrderId:guid}/accept|Authenticated|Permissions.Products.ManageStock|—|currentUser, UserId, supplierId, BusinessId|
|62|PUT /api/seller/b2b/purchase-orders/{purchaseOrderId:guid}/eta|Authenticated|Permissions.Products.ManageStock|—|currentUser, UserId, supplierId, BusinessId|
|63|GET /api/b2b/purchase-orders/{purchaseOrderId:guid}/eta-history|Authenticated|Permissions.Products.ManageStock|—|businessId, currentUser, UserId, BusinessId|
|64|POST /api/seller/b2b/purchase-orders/{purchaseOrderId:guid}/reject|Authenticated|Permissions.Products.ManageStock|—|currentUser, UserId, supplierId, BusinessId|
|65|POST /api/b2b/purchase-orders/{purchaseOrderId:guid}/receive|Authenticated|Permissions.Products.ManageStock|—|currentUser, UserId, BusinessId, BranchId, ProductId, VariantId|
|66|POST /api/b2b/purchase-orders/{purchaseOrderId:guid}/cancel|Authenticated|Permissions.Products.ManageStock|—|businessId, currentUser, UserId, BusinessId|
|67|GET /api/seller/b2b/procurement/analytics|Authenticated|Permissions.Products.ManageStock|—|businessId, currentUser, UserId, BusinessId, supplierId|
|68|GET /api/seller/b2b/procurement/supplier-reliability|Authenticated|Permissions.Products.ManageStock|—|businessId, currentUser, UserId, BusinessId|
|69|GET /api/admin/marketplace/b2b-commission-policy|Authenticated|—|—|currentUser, UserId|
|70|PUT /api/admin/marketplace/b2b-commission-policy|Authenticated|—|—|currentUser, UserId|
|71|POST /api/b2b/purchase-orders/{purchaseOrderId:guid}/checkout|Authenticated|Permissions.Products.ManageStock|—|currentUser, UserId, BusinessId, ProductId, paymentId, PaymentId|
|72|POST /api/payments/b2b-purchase-orders/checkout-callback|No policy metadata|—|—|paymentId, PaymentId|
|73|POST /api/admin/b2b/purchase-orders/{purchaseOrderId:guid}/refund|Authenticated|—|—|currentUser, UserId, PaymentId|
|74|GET /api/admin/b2b/refunds|Authenticated|—|—|currentUser, UserId, PaymentId|
|75|POST /api/admin/b2c/payments/{paymentId:guid}/refunds|Authenticated|—|—|paymentId, currentUser, UserId, PaymentId, OrderId, ProductId, BusinessId|
|76|GET /api/admin/b2c/refunds|Authenticated|—|—|currentUser, UserId, OrderId, PaymentId|
|77|GET /api/seller/orders/advanced-analytics|No policy metadata|Permissions.Business.View|—|businessId, BusinessId, currentUser, UserId|
|78|GET /api/seller/reports/store-performance|No policy metadata|Permissions.Business.View|—|businessId, BusinessId, currentUser, UserId|
|79|GET /api/businesses/{businessId:guid}/seller-plan-payments|Authenticated|Business.View|—|businessId|
|80|POST /api/admin/businesses/{businessId:guid}/approve|Authenticated, (Admin / SuperAdmin)|—|—|businessId|
|81|POST /api/admin/businesses/{businessId:guid}/close|Authenticated, (Admin / SuperAdmin)|—|—|businessId|
|82|POST /api/promotions|Authenticated|Promotions.Create|—|Check delegated scope|
|83|GET /api/promotions|Authenticated|Promotions.View|—|Check delegated scope|
|84|GET /api/promotions/active|No policy metadata|—|—|Check delegated scope|
|85|POST /api/promotions/{promotionId:guid}/pause|Authenticated|Promotions.Pause|—|Check delegated scope|
|86|POST /api/promotions/{promotionId:guid}/cancel|Authenticated|Promotions.Delete|—|Check delegated scope|
|87|PUT /api/promotions/{promotionId:guid}|Authenticated|Promotions.Update|—|Check delegated scope|
|88|POST /api/promotions/{promotionId:guid}/activate|Authenticated|Promotions.Activate|—|Check delegated scope|
|89|GET /api/promotions/{promotionId:guid}|Authenticated|Promotions.View|—|Check delegated scope|
|90|GET /api/customer/pazora/decision-branches|Authenticated, Handler assertion should evaluate to true.|—|—|currentUser, UserId, BusinessId, BranchId|
|91|POST /api/customer/pazora/decision-plan|Authenticated, Handler assertion should evaluate to true.|—|—|currentUser, UserId|
|92|GET /api/customer/nutrition/smart-basket|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|93|ANY /hubs/notifications/negotiate|Authenticated|—|—|Check delegated scope|
|94|ANY /hubs/notifications|Authenticated|—|—|Check delegated scope|
|95|GET /api/cart/|Authenticated, (Customer)|—|—|Check delegated scope|
|96|GET /api/cart/nutrition|Authenticated, (Customer)|—|—|Check delegated scope|
|97|POST /api/cart/items|Authenticated, (Customer)|—|—|ProductId, VariantId|
|98|DELETE /api/cart/items/lines/{cartItemId:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|99|DELETE /api/cart/|Authenticated, (Customer)|—|—|Check delegated scope|
|100|PUT /api/cart/items/lines/{cartItemId:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|101|POST /api/nutrition/recipes/|Authenticated, (Customer)|—|—|Check delegated scope|
|102|GET /api/nutrition/recipes/{id:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|103|PUT /api/nutrition/recipes/{id:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|104|DELETE /api/nutrition/recipes/{id:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|105|POST /api/nutrition/recipes/plans|Authenticated, (Customer)|—|—|Check delegated scope|
|106|PUT /api/nutrition/recipes/plans/{id:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|107|GET /api/nutrition/recipes/plans/{id:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|108|GET /api/nutrition/recipes/plans/{id:guid}/shopping-list|Authenticated, (Customer)|—|—|businessId, branchId|
|109|POST /api/categories/|Authenticated|Categories.Create|—|Check delegated scope|
|110|GET /api/categories/|Authenticated|Categories.View|—|Check delegated scope|
|111|GET /api/categories/{id:guid}|Authenticated|Categories.View|—|Check delegated scope|
|112|PUT /api/categories/{id:guid}|Authenticated|Categories.Update|—|Check delegated scope|
|113|PATCH /api/categories/{id:guid}/deactivate|Authenticated|Categories.Deactivate|—|Check delegated scope|
|114|PATCH /api/categories/{id:guid}/activate|Authenticated|Categories.Activate|—|Check delegated scope|
|115|POST /api/products/{id:guid}/nutrition/import|Authenticated|Products.Update|—|Check delegated scope|
|116|GET /api/products/{id:guid}/nutrition|Authenticated|Products.Update|—|Check delegated scope|
|117|PATCH /api/products/{id:guid}/activate|Authenticated|Products.Activate|—|Check delegated scope|
|118|POST /api/products/{id:guid}/option-groups/{optionGroupId:guid}/options|Authenticated|Products.Update|—|Check delegated scope|
|119|PATCH /api/products/{id:guid}/deactivate|Authenticated|Products.Deactivate|—|Check delegated scope|
|120|PATCH /api/products/{id:guid}/stock/add|Authenticated|Products.ManageStock|—|BranchId, businessId|
|121|PATCH /api/products/{id:guid}/stock/remove|Authenticated|Products.ManageStock|—|BranchId, businessId|
|122|POST /api/products/|Authenticated|Products.Create|—|Check delegated scope|
|123|DELETE /api/products/{id:guid}|Authenticated|Products.Delete|—|Check delegated scope|
|124|POST /api/products/{id:guid}/variants|Authenticated|Products.Update|—|Check delegated scope|
|125|PUT /api/products/{id:guid}/nutrition|Authenticated|Products.Update|—|ProductId|
|126|POST /api/products/{id:guid}/option-groups|Authenticated|Products.Update|—|Check delegated scope|
|127|GET /api/products/|No policy metadata|—|—|BusinessId, BranchId|
|128|PATCH /api/products/{id:guid}/nutrition/verify|Authenticated|Products.Update|—|Check delegated scope|
|129|GET /api/products/{id:guid}/reviews|No policy metadata|—|—|Check delegated scope|
|130|POST /api/products/{id:guid}/reviews|Authenticated, (Customer)|—|—|OrderId|
|131|GET /api/products/{id:guid}/reviewable-orders|Authenticated, (Customer)|—|—|Check delegated scope|
|132|GET /api/products/{id:guid}|No policy metadata|—|—|Check delegated scope|
|133|PUT /api/products/{id:guid}|Authenticated|Products.Update|—|Check delegated scope|
|134|POST /api/orders/|Authenticated, (Customer)|—|—|Check delegated scope|
|135|GET /api/orders/|Authenticated, (Customer)|—|—|Check delegated scope|
|136|GET /api/orders/business/{businessId:guid}|Authenticated|Orders.View|—|businessId|
|137|GET /api/orders/{id:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|138|PATCH /api/orders/{id:guid}/processing|Authenticated, (Seller / StoreManager / Owner / Admin / SuperAdmin)|Orders.Manage|—|Check delegated scope|
|139|PATCH /api/orders/{id:guid}/ship|Authenticated, (Seller / StoreManager / Owner / Admin / SuperAdmin)|Orders.Manage|—|Check delegated scope|
|140|GET /api/orders/business/{businessId:guid}/{orderId:guid}|Authenticated|Orders.View|—|businessId, orderId|
|141|PATCH /api/orders/{id:guid}/deliver|Authenticated, (Seller / StoreManager / DeliveryDriver / Owner / Admin / SuperAdmin)|Orders.Deliver|—|Check delegated scope|
|142|PATCH /api/orders/{id:guid}/cancel|Authenticated|Orders.Cancel|—|Check delegated scope|
|143|PATCH /api/orders/customer/{id:guid}/cancel|Authenticated, (Customer)|—|—|Check delegated scope|
|144|POST /api/payments/orders/{orderId:guid}|Authenticated, (Customer)|—|—|orderId|
|145|POST /api/payments/subscriptions/{subscriptionId:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|146|GET /api/payments/subscriptions/{subscriptionId:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|147|GET /api/payments/subscriptions/checkout-result|Authenticated, (Customer)|—|—|Check delegated scope|
|148|POST /api/payments/subscriptions/checkout-callback|No policy metadata|—|—|paymentId|
|149|POST /api/payments/orders/checkout-callback|No policy metadata|—|—|paymentId, PaymentId, OrderId, orderId|
|150|POST /api/payments/seller-plans/checkout-callback|No policy metadata|—|—|paymentId, businessId, BusinessId, PaymentId|
|151|POST /api/payments/subscriptions/complete|Authenticated, (Customer)|—|—|PaymentId|
|152|GET /api/payments/orders/{orderId:guid}|Authenticated, (Customer)|—|—|orderId|
|153|POST /api/admin/revenue/settlements/iyzico/import|Authenticated, (Admin / SuperAdmin)|—|—|currentUser, UserId, PaymentId|
|154|GET /api/admin/revenue/settlements/|Authenticated, (Admin / SuperAdmin)|—|—|Check delegated scope|
|155|GET /api/admin/revenue/settlements/{batchId:guid}|Authenticated, (Admin / SuperAdmin)|—|—|Check delegated scope|
|156|POST /api/admin/revenue/settlements/{batchId:guid}/bank-match|Authenticated, (Admin / SuperAdmin)|—|—|Check delegated scope|
|157|GET /api/admin/marketplace-approvals/|Authenticated, (Admin / SuperAdmin)|—|—|PaymentId|
|158|POST /api/admin/marketplace-approvals/{id:guid}/reconcile|Authenticated, (Admin / SuperAdmin)|—|—|currentUser, UserId|
|159|POST /api/seller/ai/retail-evidence/{businessId:guid}/closeouts|Authenticated|—|AI.DemandForecasting|businessId, BranchId|
|160|POST /api/seller/ai/retail-evidence/{businessId:guid}/sales-observations|Authenticated|—|AI.DemandForecasting|businessId, BranchId, ProductId, VariantId|
|161|POST /api/seller/ai/retail-evidence/{businessId:guid}/availability-observations|Authenticated|—|AI.DemandForecasting|businessId, BranchId, ProductId, VariantId|
|162|POST /api/seller/ai/retail-evidence/{businessId:guid}/unfulfilled-demand|Authenticated|—|AI.DemandForecasting|businessId, BranchId, ProductId, VariantId|
|163|POST /api/auth/register|No policy metadata|—|—|Check delegated scope|
|164|POST /api/auth/login|No policy metadata|—|—|UserId|
|165|POST /api/auth/refresh|No policy metadata|—|—|UserId|
|166|POST /api/auth/logout|No policy metadata|—|—|Check delegated scope|
|167|POST /api/auth/forgot-password|No policy metadata|—|—|Check delegated scope|
|168|POST /api/auth/reset-password|No policy metadata|—|—|Check delegated scope|
|169|POST /api/auth/change-password|Authenticated|—|—|Check delegated scope|
|170|PUT /api/auth/identity-number|Authenticated|—|—|Check delegated scope|
|171|POST /api/subscriptions/|Authenticated, (Customer)|—|—|BusinessId|
|172|GET /api/subscriptions/|Authenticated, (Customer)|—|—|Check delegated scope|
|173|GET /api/subscriptions/{id:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|174|PUT /api/subscriptions/{id:guid}|Authenticated, (Customer)|—|—|Check delegated scope|
|175|POST /api/subscriptions/{id:guid}/skip|Authenticated, (Customer)|—|—|Check delegated scope|
|176|POST /api/subscriptions/{id:guid}/cancel|Authenticated, (Customer)|—|—|Check delegated scope|
|177|POST /api/subscriptions/{id:guid}/generate-order|Authenticated, (Admin / SuperAdmin)|—|—|Check delegated scope|
|178|POST /api/subscriptions/business/{businessId:guid}/{subscriptionId:guid}/skip|Authenticated|Subscriptions.Skip|Subscriptions.Management|businessId|
|179|POST /api/subscriptions/business/{businessId:guid}/{subscriptionId:guid}/cancel|Authenticated|Subscriptions.Cancel|Subscriptions.Management|businessId|
|180|GET /api/subscriptions/business/{businessId:guid}|Authenticated|Subscriptions.View|Subscriptions.Management|businessId|
|181|GET /api/admin/dashboard|Authenticated, (Admin / SuperAdmin)|—|—|Check delegated scope|
|182|GET /api/admin/businesses/pending|Authenticated, (Admin / SuperAdmin)|—|—|Check delegated scope|
|183|GET /api/admin/seller-plans/|Authenticated, (SuperAdmin)|—|—|Check delegated scope|
|184|POST /api/admin/seller-plans/|Authenticated, (SuperAdmin)|—|—|Check delegated scope|
|185|PUT /api/admin/seller-plans/{id:guid}|Authenticated, (SuperAdmin)|—|—|Check delegated scope|
|186|GET /api/admin/seller-plan-management/subscriptions|Authenticated, (SuperAdmin)|—|—|Check delegated scope|
|187|GET /api/admin/seller-plan-management/payments|Authenticated, (SuperAdmin)|—|—|Check delegated scope|
|188|POST /api/admin/seller-plan-management/payments/{paymentId:guid}/refund|Authenticated, (SuperAdmin)|—|—|paymentId|
|189|GET /api/admin/seller-plan-management/refunds|Authenticated, (SuperAdmin)|—|—|BusinessId|
|190|GET /api/users/|Authenticated, (Admin / SuperAdmin)|—|—|Check delegated scope|
|191|GET /api/users/{userId:guid}|Authenticated|—|—|userId|
|192|PUT /api/users/me/identity-number|Authenticated|—|—|Check delegated scope|
|193|GET /api/users/addresses/|Authenticated|—|—|Check delegated scope|
|194|POST /api/users/addresses/|Authenticated|—|—|Check delegated scope|
|195|PUT /api/users/addresses/{id:guid}|Authenticated|—|—|Check delegated scope|
|196|DELETE /api/users/addresses/{id:guid}|Authenticated|—|—|Check delegated scope|
|197|PUT /api/users/addresses/{id:guid}/default|Authenticated|—|—|Check delegated scope|
|198|POST /api/customer/shopping/chat|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|199|GET /api/customer/health-profile/|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|200|POST /api/customer/health-profile/consent|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|201|DELETE /api/customer/health-profile/consent|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|202|POST /api/customer/health-profile/allergies|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|203|DELETE /api/customer/health-profile/allergies/{allergen:int}|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|204|PUT /api/customer/health-profile/dietary-preferences|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|205|PUT /api/customer/health-profile/nutrition-goals|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|206|POST /api/customer/nutrition/chat|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|207|GET /api/customer/nutrition/recommendations|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|208|GET /api/customer/nutrition/products/{productId:guid}/analysis|Authenticated, Handler assertion should evaluate to true.|—|—|productId|
|209|POST /api/customer/nutrition/products/search|Authenticated, Handler assertion should evaluate to true.|—|—|Check delegated scope|
|210|GET /api/customer/wishlist/|Authenticated, Handler assertion should evaluate to true.|—|—|customerId, currentUser, UserId, CustomerId, ProductId, BusinessId, VariantId|
|211|POST /api/customer/wishlist/{productId:guid}|Authenticated, Handler assertion should evaluate to true.|—|—|productId, customerId, currentUser, UserId, ProductId, CustomerId|
|212|DELETE /api/customer/wishlist/{productId:guid}|Authenticated, Handler assertion should evaluate to true.|—|—|productId, customerId, currentUser, UserId, ProductId, CustomerId|
|213|GET /api/notifications/|Authenticated|—|—|Check delegated scope|
|214|GET /api/notifications/unread-count|Authenticated|—|—|Check delegated scope|
|215|PATCH /api/notifications/{notificationId:guid}/read|Authenticated|—|—|Check delegated scope|
|216|PATCH /api/notifications/read-all|Authenticated|—|—|Check delegated scope|
