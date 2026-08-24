using TheEmptyRoom.Infrastructure.Models;

namespace TheEmptyRoom.Infrastructure.Interfaces;

public interface IAuthService
{
    Task<(User User, string Token)> RegisterAsync(string username, string email, string password);
    Task<(User User, string Token)> LoginAsync(string usernameOrEmail, string password);
}
