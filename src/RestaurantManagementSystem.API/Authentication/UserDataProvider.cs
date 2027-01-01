using System.Security.Claims;
using RestaurantManagementSystem.Application.Exceptions;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.API.Authentication;

public class UserDataProvider : IUserDataProvider
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public UserDataProvider(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public UserData GetCurrentUser()
    {
        ClaimsPrincipal? user = _httpContextAccessor.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated != true)
        {
            throw new AuthenticationFailedException("User is not authenticated.");
        }

        string? id = user.FindFirstValue(ClaimTypes.NameIdentifier);
        string? username = user.FindFirstValue(ClaimTypes.Name);
        string? role = user.FindFirstValue(ClaimTypes.Role);

        if (!Guid.TryParse(id, out Guid userId) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(role))
        {
            throw new AuthenticationFailedException("Invalid user claims.");
        }

        return new UserData(userId, username, role);
    }
}