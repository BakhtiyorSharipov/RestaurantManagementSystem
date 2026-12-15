namespace RestaurantManagementSystem.Application.Requests.Authentication;

public record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword,
    string ConfirmNewPassword);