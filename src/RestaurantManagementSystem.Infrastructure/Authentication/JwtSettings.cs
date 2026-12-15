namespace RestaurantManagementSystem.Infrastructure.Authentication;

public class JwtSettings
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = null!;
    public string Audience { get; set; } = null!;
    public string SecretKey { get; set; } = null!;

    public int AdminExpirationInMinutes { get; set; } = 30;
    public int EmployeeExpirationInHours { get; set; } = 12;
}