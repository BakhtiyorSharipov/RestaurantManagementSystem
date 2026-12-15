using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.ReactivateProduct;

public class ReactivateProductCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<ReactivateProductCommand>
{
    public async Task Handle(
        ReactivateProductCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to reactivate products.");
        }

        var product = await context.Products
            .FirstOrDefaultAsync(
                x => x.Id == command.Id,
                cancellationToken);

        if (product is null)
        {
            throw new KeyNotFoundException("Product not found.");
        }

        if (product.IsActive)
        {
            throw new InvalidOperationException(
                "Product is already active.");
        }

        var categoryIsActive = await context.Categories
            .AnyAsync(
                x => x.Id == product.CategoryId && x.IsActive,
                cancellationToken);

        if (!categoryIsActive)
        {
            throw new InvalidOperationException(
                "Cannot reactivate a product because its category is inactive.");
        }

        product.IsActive = true;
        product.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await context.SaveChangesAsync(cancellationToken);
    }
}