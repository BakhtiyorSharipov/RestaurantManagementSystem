using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Commands.ReactivateCategory;

public record ReactivateCategoryCommand(Guid Id) : IRequest;