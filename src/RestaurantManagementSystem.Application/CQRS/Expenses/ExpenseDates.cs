using RestaurantManagementSystem.Application.Services;

namespace RestaurantManagementSystem.Application.CQRS.Expenses;

/// <summary>Expenses can be back-dated up to a year, never dated in the future.</summary>
public static class ExpenseDates
{
    public const string Message = "The date must be today or within the past year.";

    public static bool IsAllowed(DateOnly day)
    {
        var today = BusinessClock.Today();
        return day <= today && day >= today.AddYears(-1);
    }
}
