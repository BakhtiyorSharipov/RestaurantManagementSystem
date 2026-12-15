using MediatR;
using RestaurantManagementSystem.Application.Requests.Reports;
using RestaurantManagementSystem.Application.Responses.Reports;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetExpensesReport;

public record GetExpensesReportQuery(
    GetExpensesReportRequest Request)
    : IRequest<ExpensesReportDto>;