using Bussiness_Layer.DTOs;
using DataAccess.Models;

namespace Bussiness_Layer.Abstraction
{
    public interface IUserManager
    {
        Task<List<UserResponseDto>> GetAllUserInfo();
        Task<bool> RegisterUser(RegisterUserRequestDto user);
        Task<List<UserResponseDto>> GetUserByEmailId();
        Task<bool> UpdateUsers(int authenticatedUserId, UpdateUserRequestDto user);
        Task<int> DeleteUser(int authenticatedUserId, int targetUserId);
        Task<UserResponseDto?> Login(Login login);
        Task<List<UserName>> GetUserName();
    }
}
