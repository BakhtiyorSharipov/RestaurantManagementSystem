using MediatR;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.CreateEmployee;

public record CreateEmployeeCommand(
    string Username,
    string FullName,
    string Password,
    EmployeeRole Role) : IRequest<EmployeeDto>;