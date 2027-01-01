
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Options;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Infrastructure.Authentication;

public class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly JwtSettings _jwtSettings;

    public JwtTokenGenerator(IOptionsMonitor<JwtSettings> jwtOptions)
    {
        _jwtSettings = jwtOptions.CurrentValue;

        if (string.IsNullOrWhiteSpace(_jwtSettings.SecretKey) ||
            Encoding.UTF8.GetByteCount(_jwtSettings.SecretKey) < 32)
        {
            throw new InvalidOperationException(
                "JWT secret key must contain at least 32 bytes.");
        }
    }

    public (string Token, DateTimeOffset ExpiresAt) GenerateToken(EmployeeEntity employee)
    {
        List<Claim> claims =
        [
            new Claim(JwtRegisteredClaimNames.Sub, employee.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, employee.Username),
            new Claim(ClaimTypes.NameIdentifier, employee.Id.ToString()),
            new Claim(ClaimTypes.Name, employee.Username),
            new Claim(ClaimTypes.Role, employee.Role.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            // Lets clients measure the token's lifetime without trusting their own clock.
            new Claim(JwtRegisteredClaimNames.Iat,
                EpochTime.GetIntDate(DateTime.UtcNow).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64),
            new Claim("token_version", employee.TokenVersion.ToString())
        ];

        SymmetricSecurityKey securityKey = new(
            Encoding.UTF8.GetBytes(_jwtSettings.SecretKey));

        SigningCredentials credentials = new(
            securityKey,
            SecurityAlgorithms.HmacSha256);

        int expirationMinutes = employee.Role switch
        {
            EmployeeRole.SystemAdmin or EmployeeRole.Admin =>
                _jwtSettings.AdminExpirationInMinutes,

            EmployeeRole.Cashier or EmployeeRole.Cook =>
                _jwtSettings.EmployeeExpirationInHours * 60,

            _ => throw new InvalidOperationException(
                $"Unsupported employee role: {employee.Role}")
        };

        DateTime expiration = DateTime.UtcNow.AddMinutes(expirationMinutes);

        JwtSecurityToken token = new(
            issuer: _jwtSettings.Issuer,
            audience: _jwtSettings.Audience,
            claims: claims,
            expires: expiration,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), new DateTimeOffset(expiration, TimeSpan.Zero));
    }
}
