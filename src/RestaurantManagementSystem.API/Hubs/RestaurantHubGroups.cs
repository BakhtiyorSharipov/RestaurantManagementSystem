namespace RestaurantManagementSystem.API.Hubs;

public static class RestaurantHubGroups
{
    public const string Kitchen = "kitchen";
    public const string Hall = "hall";
    public const string Admin = "admin";

    public static string Cashier(Guid employeeId)
    {
        return $"cashier:{employeeId}";
    }
}