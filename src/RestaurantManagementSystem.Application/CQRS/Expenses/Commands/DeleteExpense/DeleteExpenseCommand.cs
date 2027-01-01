using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Commands.DeleteExpense;

public record DeleteExpenseCommand(Guid Id) : IRequest<Unit>;
