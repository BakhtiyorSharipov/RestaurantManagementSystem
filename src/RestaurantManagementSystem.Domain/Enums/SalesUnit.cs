namespace RestaurantManagementSystem.Domain.Enums;

/// <summary>How a product is sold and counted. Piece, Portion and Box are whole numbers.</summary>
public enum SalesUnit
{
    Piece = 0,
    Kilogram = 1,
    Gram = 2,
    Litre = 3,
    Portion = 4,
    Box = 5
}
