using RestaurantManagementSystem.Application.Requests.Common;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Requests.Employees;

public record GetEmployeesRequest : PaginationRequest
{
    public string? Search { get; init; }
    public EmployeeRole? Role { get; init; }
    public bool? IsActive { get; init; }
}