using MediatR;
using RestaurantManagementSystem.Application.Requests.Reports;
using RestaurantManagementSystem.Application.Responses.Reports;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetSalesReport;

public record GetSalesReportQuery(GetSalesReportRequest Request)
    : IRequest<SalesReportDto>;