using MediatR;
using RestaurantManagementSystem.Application.Requests.Employees;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.UpdateEmployee;

public record UpdateEmployeeCommand(
    Guid Id,
    UpdateEmployeeRequest Request) : IRequest<EmployeeDto>;