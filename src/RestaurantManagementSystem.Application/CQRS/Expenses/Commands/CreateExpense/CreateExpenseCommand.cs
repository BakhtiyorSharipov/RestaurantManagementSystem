using MediatR;
using RestaurantManagementSystem.Application.Requests.Expenses;
using RestaurantManagementSystem.Application.Responses.Expenses;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Commands.CreateExpense;

public record CreateExpenseCommand(CreateExpenseRequest Request)
    : IRequest<ExpenseDto>;