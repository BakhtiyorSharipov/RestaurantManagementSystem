namespace RestaurantManagementSystem.Infrastructure.Authentication;

public class InitialAdminSettings
{
    public const string SectionName = "InitialAdmin";

    public string Username { get; set; } = null!;
    public string Password { get; set; } = null!;
    public string FullName { get; set; } = null!;
}