using MediatR;
using RestaurantManagementSystem.Application.Requests.Expenses;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Expenses;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Queries.GetExpenses;

public record GetExpensesQuery(GetExpensesRequest Request)
    : IRequest<PaginationResponse<ExpenseDto>>;