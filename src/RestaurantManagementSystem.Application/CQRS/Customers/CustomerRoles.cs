using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Customers;

/// <summary>
/// Managers (SystemAdmin, Admin) run customer accounts. Cashiers find customers, add new ones,
/// take their payments and see what they owe.
/// </summary>
internal static class CustomerRoles
{
    public static bool IsManager(IUserDataProvider users)
    {
        var role = users.GetCurrentUser().Role;
        return role is nameof(EmployeeRole.SystemAdmin) or nameof(EmployeeRole.Admin);
    }

    public static void RequireManager(IUserDataProvider users)
    {
        if (!IsManager(users))
        {
            throw new ForbiddenException("Only managers can change customer accounts.");
        }
    }

    public static void RequireTill(IUserDataProvider users)
    {
        if (!IsManager(users) && users.GetCurrentUser().Role != nameof(EmployeeRole.Cashier))
        {
            throw new ForbiddenException("You are not allowed to use customer accounts.");
        }
    }
}
