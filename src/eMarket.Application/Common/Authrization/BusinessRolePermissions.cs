using eMarket.Domain.Businesses.ValueObjects;
using static eMarket.Application.Common.Authorization.Permissions;

namespace eMarket.Application.Common.Authorization;

public static class BusinessRolePermissions
{
    private static readonly IReadOnlyDictionary<int, HashSet<string>> PermissionsMap =
        new Dictionary<int, HashSet<string>>
        {
            [BusinessRole.Owner.Id] =
            [
                Business.View,
                Business.Update,
                Business.ManageMembers,
                Business.ManageRoles,
                Business.TransferOwnership,
                Business.Suspend,
                Business.Activate,
                Branches.View,
                 Branches.Manage,
                Products.View,
                Products.Create,
                Products.Update,
                Products.Delete,
                Products.Activate,
                Products.Deactivate,
                Products.ManageStock,
               Permissions.Promotions.View,
Permissions.Promotions.Create,
Permissions.Promotions.Update,
Permissions.Promotions.Delete,
Permissions.Promotions.Activate,
Permissions.Promotions.Pause,
                Categories.View,
                Categories.Create,
                Categories.Update,
                Categories.Delete,
                Categories.Activate,
                Categories.Deactivate,

                Orders.View,
                Orders.Manage,
                Orders.Cancel,
                Orders.Deliver,

                Payments.View,
                Payments.Manage,

                Permissions.Subscriptions.View,
                Permissions.Subscriptions.Skip,
                Permissions.Subscriptions.Cancel

            ],

            [BusinessRole.Manager.Id] =
            [
                Business.View,
                Business.Update,
                Business.ManageMembers,
                Branches.View,
                Branches.Manage,
                Products.View,
                Products.Create,
                Products.Update,
                Products.Activate,
                Products.Deactivate,
                Products.ManageStock,

                Categories.View,
                Categories.Create,
                Categories.Update,
                Categories.Activate,
                Categories.Deactivate,

                Orders.View,
                Orders.Manage,
                Orders.Cancel,
                Orders.Deliver,
                Permissions.Subscriptions.View,
                Payments.View
            ],

            [BusinessRole.InventoryManager.Id] =
            [
                Business.View,
                Products.View,
                Products.ManageStock,
                Branches.View,
                Categories.View
            ],

            [BusinessRole.Cashier.Id] =
            [
                Business.View,
                Branches.View,
                Products.View,
                Orders.View,
                Orders.Manage,
                Payments.View,
                Payments.Manage
            ],

            [BusinessRole.DeliveryManager.Id] =
            [
                Business.View,
                Branches.View,
                Orders.View,
                Orders.Deliver
            ],

            [BusinessRole.Accountant.Id] =
            [
                Business.View,
                Branches.View,
                Orders.View,
                Payments.View
            ],

            [BusinessRole.Employee.Id] =
            [
                Business.View,
                Products.View,
                Branches.View,
                Orders.View,
                Categories.View
            ]
        };

    public static bool HasPermission(
        BusinessRole role,
        string permission)
        => PermissionsMap.TryGetValue(role.Id, out var permissions) &&
           permissions.Contains(permission);
}
