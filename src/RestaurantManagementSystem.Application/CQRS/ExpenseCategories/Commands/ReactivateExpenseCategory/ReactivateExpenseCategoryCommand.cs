using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.ReactivateExpenseCategory;

public record ReactivateExpenseCategoryCommand(Guid Id) : IRequest;