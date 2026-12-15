using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Authentication;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Commands.Login;

public class LoginCommandHandler : IRequestHandler<LoginCommand, LoginResponse>
{
    private readonly IRestaurantDbContext _context;
    private readonly IPasswordService _passwordService;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;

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

        if (employee == null || !employee.IsActive)
        {
            throw new UnauthorizedAccessException("Invalid username or password.");
        }

        bool isPasswordValid = _passwordService.VerifyPassword(
            employee,
            request.Password);

        if (!isPasswordValid)
        {
            throw new UnauthorizedAccessException("Invalid username or password.");
        }

        string accessToken = _jwtTokenGenerator.GenerateToken(employee);

        return new LoginResponse(
            accessToken,
            DateTimeOffset.UtcNow.AddMinutes(30),
            new EmployeeDto(
                employee.Id,
                employee.Username,
                employee.FullName,
                employee.Role.ToString(),
                employee.IsActive));
    }
}