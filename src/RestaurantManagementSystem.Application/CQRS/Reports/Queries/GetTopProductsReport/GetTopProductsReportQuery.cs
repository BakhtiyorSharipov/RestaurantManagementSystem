using MediatR;
using RestaurantManagementSystem.Application.Requests.Reports;
using RestaurantManagementSystem.Application.Responses.Reports;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetTopProductsReport;

public record GetTopProductsReportQuery(
    GetTopProductsReportRequest Request)
    : IRequest<TopProductsReportDto>;