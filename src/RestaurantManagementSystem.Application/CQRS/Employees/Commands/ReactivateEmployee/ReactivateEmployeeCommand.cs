using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.ReactivateEmployee;

public record ReactivateEmployeeCommand(Guid Id) : IRequest;