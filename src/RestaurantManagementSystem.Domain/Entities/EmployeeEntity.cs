using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Domain.Entities;

public class EmployeeEntity
{
    public Guid Id { get; set; }
    public string Username { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public string FullName { get; set; } = null!;
    public EmployeeRole Role { get; set; }
    public bool IsActive { get; set; }
    public int TokenVersion { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}