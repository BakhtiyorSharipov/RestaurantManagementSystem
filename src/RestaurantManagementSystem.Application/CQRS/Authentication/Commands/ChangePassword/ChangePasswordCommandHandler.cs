using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Commands.ChangePassword;

public class ChangePasswordCommandHandler
    : IRequestHandler<ChangePasswordCommand, Unit>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;
    private readonly IPasswordService _passwordService;

    public ChangePasswordCommandHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider,
        IPasswordService passwordService)
    {
        _context = context;
        _userDataProvider = userDataProvider;
        _passwordService = passwordService;
    }

    public async Task<Unit> Handle(
        ChangePasswordCommand request,
        CancellationToken cancellationToken)
    {
        var userData = _userDataProvider.GetCurrentUser();

        var employee = await _context.Employees
            .FirstOrDefaultAsync(
                employee => employee.Id == userData.Id &&
                            employee.IsActive,
                cancellationToken);

        if (employee == null)
        {
            throw new AuthenticationFailedException("Employee not found or inactive.");
        }

        bool isCurrentPasswordValid = _passwordService.VerifyPassword(
            employee,
            request.CurrentPassword);

        if (!isCurrentPasswordValid)
        {
            throw new FluentValidation.ValidationException(new[]
            {
                new FluentValidation.Results.ValidationFailure(
                    nameof(request.CurrentPassword),
                    "Current password is incorrect.")
            });
        }

        employee.PasswordHash = _passwordService.HashPassword(
            employee,
            request.NewPassword);

        employee.TokenVersion++;

        await _context.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}