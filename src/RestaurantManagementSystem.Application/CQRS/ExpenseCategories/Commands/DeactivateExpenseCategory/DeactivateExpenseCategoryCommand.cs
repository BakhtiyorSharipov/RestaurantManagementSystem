using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.DeactivateExpenseCategory;

public record DeactivateExpenseCategoryCommand(Guid Id) : IRequest;