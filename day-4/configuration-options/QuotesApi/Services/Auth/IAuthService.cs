
using QuotesApi.DTOs.Auth;

namespace QuotesApi.Services.Auth;

public interface IAuthService
{
    Task<LoginResponse?> LoginAsync(LoginRequest request);

    Task<LoginResponse?> RefreshAsync(RefreshRequest request);
}
