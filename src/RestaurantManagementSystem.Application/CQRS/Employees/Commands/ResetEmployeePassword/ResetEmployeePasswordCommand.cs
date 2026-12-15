using MediatR;
using RestaurantManagementSystem.Application.Requests.Employees;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.ResetEmployeePassword;

public record ResetEmployeePasswordCommand(
    Guid Id,
    ResetEmployeePasswordRequest Request) : IRequest;