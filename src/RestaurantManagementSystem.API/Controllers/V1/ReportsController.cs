using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetSalesReport;
using RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetTopProductsReport;
using RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetExpensesReport;
using RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetProfitLossReport;
using RestaurantManagementSystem.Application.Requests.Reports;
using RestaurantManagementSystem.Application.Responses.Reports;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Reports.ControllerRoute)]
[Authorize(Roles = "SystemAdmin,Admin")]
public class ReportsController(IMediator mediator) : ControllerBase
{
    [HttpGet("sales")]
    [ProducesResponseType(typeof(SalesReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSalesReport(
        [FromQuery] ReportDateRangeRequest request,
        CancellationToken cancellationToken)
    {
        var response = await mediator.Send(
            new GetSalesReportQuery(
                new GetSalesReportRequest(request)),
            cancellationToken);

        return Ok(response);
    }

    [HttpGet("top-products")]
    [ProducesResponseType(typeof(TopProductsReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetTopProductsReport(
        [FromQuery] ReportDateRangeRequest dateRange,
        [FromQuery] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var response = await mediator.Send(
            new GetTopProductsReportQuery(
                new GetTopProductsReportRequest(dateRange, limit)),
            cancellationToken);

        return Ok(response);
    }

    [HttpGet("expenses")]
    [ProducesResponseType(typeof(ExpensesReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetExpensesReport(
        [FromQuery] ReportDateRangeRequest request,
        CancellationToken cancellationToken)
    {
        var response = await mediator.Send(
            new GetExpensesReportQuery(
                new GetExpensesReportRequest(request)),
            cancellationToken);

        return Ok(response);
    }

    [HttpGet("profit-loss")]
    [ProducesResponseType(typeof(ProfitLossReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetProfitLossReport(
        [FromQuery] ReportDateRangeRequest request,
        CancellationToken cancellationToken)
    {
        var response = await mediator.Send(
            new GetProfitLossReportQuery(
                new GetProfitLossReportRequest(request)),
            cancellationToken);

        return Ok(response);
    }
}