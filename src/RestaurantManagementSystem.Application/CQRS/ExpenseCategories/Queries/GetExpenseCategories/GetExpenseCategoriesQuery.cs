using MediatR;
using RestaurantManagementSystem.Application.Requests.ExpenseCategories;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.ExpenseCategories;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Queries.GetExpenseCategories;

public record GetExpenseCategoriesQuery(GetExpenseCategoriesRequest Request)
    : IRequest<PaginationResponse<ExpenseCategoryDto>>;