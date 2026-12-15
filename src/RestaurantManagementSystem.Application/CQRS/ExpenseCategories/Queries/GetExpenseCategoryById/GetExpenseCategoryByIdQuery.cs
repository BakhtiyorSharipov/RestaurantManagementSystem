using MediatR;
using RestaurantManagementSystem.Application.Responses.ExpenseCategories;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Queries.GetExpenseCategoryById;

public record GetExpenseCategoryByIdQuery(Guid Id)
    : IRequest<ExpenseCategoryDto>;