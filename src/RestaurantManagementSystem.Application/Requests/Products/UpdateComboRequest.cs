namespace RestaurantManagementSystem.Application.Requests.Products;

/// <summary>
/// What a combo holds. Items are always included; each group is a choice the cashier makes.
/// Both empty turns the product back into an ordinary product.
/// </summary>
public record UpdateComboRequest(
    List<ComboItemRequest>? Items,
    List<ComboGroupRequest>? Groups);

public record ComboItemRequest(
    Guid ProductId,
    decimal Quantity = 1);

public record ComboGroupRequest(
    string Name,
    int MinChoices,
    int MaxChoices,
    List<ComboChoiceRequest>? Choices);

public record ComboChoiceRequest(
    Guid ProductId,
    decimal Quantity = 1,
    decimal ExtraPrice = 0);
