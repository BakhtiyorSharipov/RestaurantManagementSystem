using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.Interfaces.Authentication;

public interface IUserDataProvider
{
    UserData GetCurrentUser();
}