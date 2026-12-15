using MediatR;
using RestaurantManagementSystem.Application.Requests.Employees;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.ChangeEmployeeRole;

public record ChangeEmployeeRoleCommand(
    Guid Id,
    ChangeEmployeeRoleRequest Request) : IRequest<EmployeeDto>;