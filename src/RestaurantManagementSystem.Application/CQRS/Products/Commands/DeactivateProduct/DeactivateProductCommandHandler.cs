using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.DeactivateProduct;

public class DeactivateProductCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<DeactivateProductCommand>
{
    public async Task Handle(
        DeactivateProductCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to deactivate products.");
        }

        var product = await context.Products
            .FirstOrDefaultAsync(
                x => x.Id == command.Id,
                cancellationToken);

        if (product is null)
        {
            throw new KeyNotFoundException("Product not found.");
        }

        if (!product.IsActive)
        {
            throw new InvalidOperationException(
                "Product is already deactivated.");
        }

        product.IsActive = false;
        product.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await context.SaveChangesAsync(cancellationToken);
    }
}