using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Commands.DeactivateCategory;

public record DeactivateCategoryCommand(Guid Id) : IRequest;