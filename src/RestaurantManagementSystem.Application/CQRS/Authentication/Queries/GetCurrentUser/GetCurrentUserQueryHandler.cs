using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Queries.GetCurrentUser;

public class GetCurrentUserQueryHandler
    : IRequestHandler<GetCurrentUserQuery, EmployeeDto>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public GetCurrentUserQueryHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task<EmployeeDto> Handle(
        GetCurrentUserQuery request,
        CancellationToken cancellationToken)
    {
        UserData userData = _userDataProvider.GetCurrentUser();

        var employee = await _context.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(
                employee => employee.Id == userData.Id &&
                            employee.IsActive,
                cancellationToken);

        if (employee == null)
        {
            throw new AuthenticationFailedException("User is not active or does not exist.");
        }

        return new EmployeeDto(
            employee.Id,
            employee.Username,
            employee.FullName,
            employee.Role.ToString(),
            employee.IsActive);
    }
}