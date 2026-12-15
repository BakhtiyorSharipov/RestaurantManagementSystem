using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardBreakdown;
using RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardOrderStatistics;
using RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardOrderTypeBreakdown;
using RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardSalesTrend;
using RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardSummary;
using RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardTopProducts;
using RestaurantManagementSystem.Application.Requests.Dashboard;
using RestaurantManagementSystem.Application.Responses.Dashboard;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Dashboard.ControllerRoute)]
[Authorize(Roles = "SystemAdmin,Admin")]
public class DashboardController(IMediator mediator) : ControllerBase
{
    [HttpGet("summary")]
    [ProducesResponseType(typeof(DashboardSummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DashboardSummaryDto>> GetSummary(
        [FromQuery] GetDashboardSummaryRequest request,
        CancellationToken cancellationToken)
    {
        var query = new GetDashboardSummaryQuery(request);

        var response = await mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("breakdown")]
    [ProducesResponseType(typeof(DashboardBreakdownDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetBreakdown(
        [FromQuery] GetDashboardBreakdownRequest request,
        CancellationToken cancellationToken)
    {
        var response = await mediator.Send(
            new GetDashboardBreakdownQuery(request),
            cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("sales-trend")]
    [ProducesResponseType(typeof(DashboardSalesTrendDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSalesTrend(
        [FromQuery] GetDashboardSalesTrendRequest request,
        CancellationToken cancellationToken)
    {
        var response = await mediator.Send(
            new GetDashboardSalesTrendQuery(request),
            cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("top-products")]
    [ProducesResponseType(typeof(DashboardTopProductsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetTopProducts(
        [FromQuery] GetDashboardTopProductsRequest request,
        CancellationToken cancellationToken)
    {
        var response = await mediator.Send(
            new GetDashboardTopProductsQuery(request),
            cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("order-statistics")]
    [ProducesResponseType(typeof(DashboardOrderStatisticsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOrderStatistics(
        [FromQuery] GetDashboardOrderStatisticsRequest request,
        CancellationToken cancellationToken)
    {
        var response = await mediator.Send(
            new GetDashboardOrderStatisticsQuery(request),
            cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("order-type-breakdown")]
    [ProducesResponseType(typeof(DashboardOrderTypeBreakdownDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOrderTypeBreakdown(
        [FromQuery] GetDashboardOrderTypeBreakdownRequest request,
        CancellationToken cancellationToken)
    {
        var response = await mediator.Send(
            new GetDashboardOrderTypeBreakdownQuery(request),
            cancellationToken);

        return Ok(response);
    }
}