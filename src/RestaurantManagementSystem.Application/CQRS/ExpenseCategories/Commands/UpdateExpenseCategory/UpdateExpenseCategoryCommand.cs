using MediatR;
using RestaurantManagementSystem.Application.Requests.ExpenseCategories;
using RestaurantManagementSystem.Application.Responses.ExpenseCategories;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.UpdateExpenseCategory;

public record UpdateExpenseCategoryCommand(
    Guid Id,
    UpdateExpenseCategoryRequest Request) : IRequest<ExpenseCategoryDto>;