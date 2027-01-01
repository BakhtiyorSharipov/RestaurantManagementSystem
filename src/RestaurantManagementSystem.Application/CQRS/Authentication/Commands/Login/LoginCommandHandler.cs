using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Authentication;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Commands.Login;

public class LoginCommandHandler : IRequestHandler<LoginCommand, LoginResponse>
{
    private readonly IRestaurantDbContext _context;
    private readonly IPasswordService _passwordService;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;

    private static EmployeeEntity? _timingDummy;

    public LoginCommandHandler(
        IRestaurantDbContext context,
        IPasswordService passwordService,
        IJwtTokenGenerator jwtTokenGenerator)
    {
        _context = context;
        _passwordService = passwordService;
        _jwtTokenGenerator = jwtTokenGenerator;
    }

    public async Task<LoginResponse> Handle(
        LoginCommand request,
        CancellationToken cancellationToken)
    {
        var employee = await _context.Employees
            .FirstOrDefaultAsync(
                employee => employee.Username == request.Username,
                cancellationToken);

        // Always run one hash check, so response time does not reveal which usernames exist.
        bool isPasswordValid = _passwordService.VerifyPassword(
            employee ?? TimingDummy(),
            request.Password);

        if (employee == null || !employee.IsActive || !isPasswordValid)
        {
            throw new AuthenticationFailedException("Invalid username or password.");
        }

        var (accessToken, expiresAt) = _jwtTokenGenerator.GenerateToken(employee);

        return new LoginResponse(
            accessToken,
            expiresAt,
            new EmployeeDto(
                employee.Id,
                employee.Username,
                employee.FullName,
                employee.Role.ToString(),
                employee.IsActive));
    }

    private EmployeeEntity TimingDummy()
    {
        if (_timingDummy is null)
        {
            var dummy = new EmployeeEntity { Username = string.Empty, FullName = string.Empty };
            dummy.PasswordHash = _passwordService.HashPassword(dummy, Guid.NewGuid().ToString("N"));
            _timingDummy = dummy;
        }

        return _timingDummy;
    }
}
