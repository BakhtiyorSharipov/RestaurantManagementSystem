using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Categories;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Commands.UpdateCategory;

public class UpdateCategoryCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<UpdateCategoryCommand, CategoryDto>
{
    public async Task<CategoryDto> Handle(
        UpdateCategoryCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to update categories.");
        }

        var category = await context.Categories
            .FirstOrDefaultAsync(
                x => x.Id == command.Id,
                cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException("Category not found.");
        }

        var name = command.Request.Name.Trim();

        var categoryExists = await context.Categories
            .AnyAsync(
                x => x.Id != command.Id &&
                     x.Name.ToLower() == name.ToLower(),
                cancellationToken);

        if (categoryExists)
        {
            throw new InvalidOperationException(
                "A category with this name already exists.");
        }

        category.Name = name;

        await context.SaveChangesAsync(cancellationToken);

        return new CategoryDto(
            category.Id,
            category.Name,
            category.IsActive,
            category.CreatedAtUtc);
    }
}