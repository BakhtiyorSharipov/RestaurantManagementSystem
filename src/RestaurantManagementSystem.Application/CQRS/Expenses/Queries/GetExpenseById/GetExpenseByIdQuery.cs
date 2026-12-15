using MediatR;
using RestaurantManagementSystem.Application.Responses.Expenses;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Queries.GetExpenseById;

public record GetExpenseByIdQuery(Guid Id) : IRequest<ExpenseDto>;