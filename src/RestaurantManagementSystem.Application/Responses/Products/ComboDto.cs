using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Products;

/// <summary>
/// A combo's contents. BaseCost (managers only, 0 for staff) is the cost of the fixed items plus
/// the cheapest required choices: the least the combo costs to make.
/// </summary>
public record ComboDto(
    List<ComboItemDto> Items,
    List<ComboGroupDto> Groups,
    decimal BaseCost);

public record ComboItemDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    decimal Quantity,
    SalesUnit Unit,
    bool IsAvailable);

public record ComboGroupDto(
    Guid Id,
    string Name,
    int MinChoices,
    int MaxChoices,
    List<ComboChoiceDto> Choices);

public record ComboChoiceDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    decimal Quantity,
    SalesUnit Unit,
    decimal ExtraPrice,
    bool IsAvailable);
