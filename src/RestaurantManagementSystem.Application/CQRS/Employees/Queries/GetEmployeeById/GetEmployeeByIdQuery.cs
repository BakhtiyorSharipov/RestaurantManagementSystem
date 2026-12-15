using MediatR;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Queries.GetEmployeeById;

public record GetEmployeeByIdQuery(Guid Id) : IRequest<EmployeeDto>;