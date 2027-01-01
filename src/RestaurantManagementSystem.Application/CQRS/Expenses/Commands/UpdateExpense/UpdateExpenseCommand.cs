using MediatR;
using RestaurantManagementSystem.Application.Requests.Expenses;
using RestaurantManagementSystem.Application.Responses.Expenses;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Commands.UpdateExpense;

public record UpdateExpenseCommand(Guid Id, UpdateExpenseRequest Request) : IRequest<ExpenseDto>;
