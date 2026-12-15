using MediatR;
using RestaurantManagementSystem.Application.Requests.Reports;
using RestaurantManagementSystem.Application.Responses.Reports;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetProfitLossReport;

public record GetProfitLossReportQuery(
    GetProfitLossReportRequest Request)
    : IRequest<ProfitLossReportDto>;