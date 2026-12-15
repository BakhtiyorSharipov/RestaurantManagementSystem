using MediatR;
using RestaurantManagementSystem.Application.Requests.Employees;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Queries.GetEmployees;

public record GetEmployeesQuery(GetEmployeesRequest Request) : IRequest<PaginationResponse<EmployeeDto>>;