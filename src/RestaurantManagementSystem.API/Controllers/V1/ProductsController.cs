using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.Products.Commands.CreateProduct;
using RestaurantManagementSystem.Application.CQRS.Products.Commands.DeactivateProduct;
using RestaurantManagementSystem.Application.CQRS.Products.Commands.ReactivateProduct;
using RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateCombo;
using RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateProduct;
using RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProductById;
using RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProducts;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Products;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Products.ControllerRoute)]
public class ProductsController : ControllerBase
{
    private readonly IMediator _mediator;

    public ProductsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost]
    [Authorize(Roles = "SystemAdmin,Admin")]
    [ProducesResponseType(typeof(ProductDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<ProductDto>> CreateProduct(
        [FromForm] CreateProductRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateProductCommand(request);
        var response = await _mediator.Send(command, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, response);
    }

    [HttpGet]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier,Cook")]
    [ProducesResponseType(typeof(PaginationResponse<ProductListDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PaginationResponse<ProductListDto>>> GetProducts(
        [FromQuery] GetProductsRequest request,
        CancellationToken cancellationToken)
    {
        var query = new GetProductsQuery(request);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }

    [HttpGet("{id}")]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier,Cook")]
    [ProducesResponseType(typeof(ProductDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductDto>> GetProductById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var query = new GetProductByIdQuery(id);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }

    [HttpPut("{id}")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    [ProducesResponseType(typeof(ProductDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductDto>> UpdateProduct(
        Guid id,
        [FromForm] UpdateProductRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateProductCommand(id, request);

        var response = await _mediator.Send(command, cancellationToken);

        return Ok(response);
    }

    // What a combo holds (fixed items and choice groups). JSON, unlike the product form.
    [HttpPut("{id:guid}/combo")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    [ProducesResponseType(typeof(ComboDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ComboDto>> UpdateCombo(
        Guid id,
        [FromBody] UpdateComboRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _mediator.Send(
            new UpdateComboCommand(id, request),
            cancellationToken);

        return Ok(response);
    }

    [HttpPut("{id:guid}/deactivate")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeactivateProduct(
        Guid id,
        CancellationToken cancellationToken)
    {
        await _mediator.Send(
            new DeactivateProductCommand(id),
            cancellationToken);

        return NoContent();
    }

    [HttpPut("{id}/reactivate")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ReactivateProduct(
        Guid id,
        CancellationToken cancellationToken)
    {
        await _mediator.Send(
            new ReactivateProductCommand(id),
            cancellationToken);

        return NoContent();
    }
}