using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Products;
using RestaurantManagementSystem.Application.Services.Products;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateCombo;

/// <summary>Sets what a combo holds; an empty request turns it back into an ordinary product.</summary>
public class UpdateComboCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<UpdateComboCommand, ComboDto>
{
    public async Task<ComboDto> Handle(
        UpdateComboCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new ForbiddenException("You are not allowed to change combos.");
        }

        var product = await context.Products
            .FirstOrDefaultAsync(x => x.Id == command.ProductId, cancellationToken)
            ?? throw new KeyNotFoundException("Product not found.");

        await ComboMenu.SaveAsync(context, product, command.Request, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);

        return await ComboMenu.LoadAsync(context, product.Id, forStaff: false, CancellationToken.None)
            ?? new ComboDto([], [], 0);
    }
}
