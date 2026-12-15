namespace RestaurantManagementSystem.Domain.Entities;

public class OrderNumberCounterEntity
{
    public DateOnly BusinessDate { get; set; }
    public int LastNumber { get; set; }
}