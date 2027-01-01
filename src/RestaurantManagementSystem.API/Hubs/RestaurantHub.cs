using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.API.Hubs;

[AllowAnonymous]
public class RestaurantHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var user = Context.User;

        if (user?.Identity?.IsAuthenticated == true)
        {
            var id = user.FindFirstValue(ClaimTypes.NameIdentifier);
            var role = user.FindFirstValue(ClaimTypes.Role);

            if (!Enum.TryParse<EmployeeRole>(role, out var employeeRole) ||
                !Enum.IsDefined(employeeRole))
            {
                Context.Abort();
                return;
            }
            
            if (!Guid.TryParse(id, out var employeeId) ||
                string.IsNullOrWhiteSpace(role))
            {
                Context.Abort();
                return;
            }
            
            if (role == nameof(EmployeeRole.Cashier) ||
                role == nameof(EmployeeRole.Admin) ||
                role == nameof(EmployeeRole.SystemAdmin))
            {
                await Groups.AddToGroupAsync(
                    Context.ConnectionId,
                    RestaurantHubGroups.Cashier(employeeId));
            }

            if (role == nameof(EmployeeRole.Cook) ||
                role == nameof(EmployeeRole.Admin) ||
                role == nameof(EmployeeRole.SystemAdmin))
            {
                await Groups.AddToGroupAsync(
                    Context.ConnectionId,
                    RestaurantHubGroups.Kitchen);
            }

            if (role == nameof(EmployeeRole.Admin) ||
                role == nameof(EmployeeRole.SystemAdmin))
            {
                await Groups.AddToGroupAsync(
                    Context.ConnectionId,
                    RestaurantHubGroups.Admin);
            }
        }

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            RestaurantHubGroups.Hall);

        await base.OnConnectedAsync();
    }
}