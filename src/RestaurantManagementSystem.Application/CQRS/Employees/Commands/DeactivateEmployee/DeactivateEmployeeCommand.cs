using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.DeactivateEmployee;

public record DeactivateEmployeeCommand(Guid Id) : IRequest;