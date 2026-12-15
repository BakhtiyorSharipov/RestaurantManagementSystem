using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Commands.DeactivateCategory;

public class DeactivateCategoryCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<DeactivateCategoryCommand>
{
    public async Task Handle(
        DeactivateCategoryCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to deactivate categories.");
        }

        var category = await context.Categories
            .FirstOrDefaultAsync(
                x => x.Id == command.Id,
                cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException("Category not found.");
        }

        if (!category.IsActive)
        {
            throw new InvalidOperationException(
                "Category is already deactivated.");
        }

        category.IsActive = false;

        await context.SaveChangesAsync(cancellationToken);
    }
}