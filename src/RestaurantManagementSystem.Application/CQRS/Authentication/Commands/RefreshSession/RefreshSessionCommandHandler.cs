using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Authentication;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Commands.RefreshSession;

// The request already passed the token-version check, so the employee is active and the token is
// not revoked. A password change or deactivation still ends every session as before.
public class RefreshSessionCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider,
    IJwtTokenGenerator jwtTokenGenerator)
    : IRequestHandler<RefreshSessionCommand, LoginResponse>
{
    public async Task<LoginResponse> Handle(RefreshSessionCommand command, CancellationToken cancellationToken)
    {
        var userId = userDataProvider.GetCurrentUser().Id;

        var employee = await context.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == userId && x.IsActive, cancellationToken)
            ?? throw new AuthenticationFailedException("User is not active or does not exist.");

        var (token, expiresAt) = jwtTokenGenerator.GenerateToken(employee);

        return new LoginResponse(
            token,
            expiresAt,
            new EmployeeDto(
                employee.Id,
                employee.Username,
                employee.FullName,
                employee.Role.ToString(),
                employee.IsActive));
    }
}
