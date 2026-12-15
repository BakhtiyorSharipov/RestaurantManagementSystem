using MediatR;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Queries.GetCurrentUser;

public record GetCurrentUserQuery : IRequest<EmployeeDto>;