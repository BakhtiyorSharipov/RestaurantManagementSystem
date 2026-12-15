using MediatR;
using RestaurantManagementSystem.Application.Requests.ExpenseCategories;
using RestaurantManagementSystem.Application.Responses.ExpenseCategories;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.CreateExpenseCategory;

public record CreateExpenseCategoryCommand(CreateExpenseCategoryRequest Request)
    : IRequest<ExpenseCategoryDto>;