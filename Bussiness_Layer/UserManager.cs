using Bussiness_Layer.Abstraction;
using Bussiness_Layer.DTOs;
using Bussiness_Layer.Security;
using DataAccess.Models;
using DataAccess.Repositories.Abstraction;

namespace Bussiness_Layer
{
    public class UserManager : IUserManager
    {
        private const int MaxPhoneNoLength = 20;
        private readonly IUserRepository _repository;
        private readonly IPasswordHasher _passwordHasher;

        public UserManager(IUserRepository repository, IPasswordHasher passwordHasher)
        {
            _repository = repository;
            _passwordHasher = passwordHasher;
        }

        public async Task<int> DeleteUser(int authenticatedUserId, int targetUserId)
        {
            if (targetUserId != authenticatedUserId)
            {
                throw new UnauthorizedAccessException("Cannot delete another user's account.");
            }

            return await _repository.DeleteUser(targetUserId).ConfigureAwait(false);
        }

        public async Task<List<UserResponseDto>> GetAllUserInfo()
        {
            var result = await _repository.GetAllUser().ConfigureAwait(false);
            return result.Select(MapToDto).ToList();
        }

        public async Task<UserResponseDto?> Login(Login login)
        {
            if (login is null ||
                string.IsNullOrWhiteSpace(login.Email) ||
                string.IsNullOrEmpty(login.Password))
            {
                return null;
            }

            Users? user = await _repository.GetUserByEmail(login.Email.Trim()).ConfigureAwait(false);
            if (user is null || user.IsActive == 0)
            {
                return null;
            }

            if (!_passwordHasher.VerifyPassword(login.Password, user.Password))
            {
                return null;
            }

            return MapToDto(user);
        }

        public async Task<List<UserResponseDto>> GetUserByEmailId()
        {
            var result = await _repository.GetUserEmails().ConfigureAwait(false);
            return result.Select(MapToDto).ToList();
        }

        public async Task<List<UserName>> GetUserName()
        {
            return await _repository.GetUserName().ConfigureAwait(false);
        }

        public async Task<bool> RegisterUser(RegisterUserRequestDto request)
        {
            if (request is null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new ArgumentException("Name is required.", nameof(request));
            }

            if (string.IsNullOrWhiteSpace(request.Email))
            {
                throw new ArgumentException("Email is required.", nameof(request));
            }

            if (string.IsNullOrWhiteSpace(request.Password))
            {
                throw new ArgumentException("Password is required.", nameof(request));
            }

            string phoneNo = ValidatePhoneNo(request.PhoneNo, nameof(request));
            string normalizedEmail = request.Email.Trim();

            Users? existing = await _repository.GetUserByEmail(normalizedEmail).ConfigureAwait(false);
            if (existing is not null)
            {
                return false;
            }

            var user = new Users
            {
                Name = request.Name.Trim(),
                Email = normalizedEmail,
                Password = _passwordHasher.HashPassword(request.Password),
                PhoneNo = phoneNo,
                IsActive = 1,
                Role = "Member"
            };

            await _repository.Register(user).ConfigureAwait(false);
            return true;
        }

        public async Task<bool> UpdateUsers(int authenticatedUserId, UpdateUserRequestDto request)
        {
            if (request is null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (request.UID.HasValue && request.UID.Value != authenticatedUserId)
            {
                throw new UnauthorizedAccessException("Cannot update another user's profile.");
            }

            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new ArgumentException("Name is required.", nameof(request));
            }

            if (string.IsNullOrWhiteSpace(request.Email))
            {
                throw new ArgumentException("Email is required.", nameof(request));
            }

            string phoneNo = ValidatePhoneNo(request.PhoneNo, nameof(request));
            string normalizedEmail = request.Email.Trim();

            Users? existing = await _repository.GetUserById(authenticatedUserId).ConfigureAwait(false);
            if (existing is null)
            {
                return false;
            }

            if (!string.Equals(existing.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase))
            {
                Users? emailOwner = await _repository.GetUserByEmail(normalizedEmail).ConfigureAwait(false);
                if (emailOwner is not null && emailOwner.UID != authenticatedUserId)
                {
                    throw new ArgumentException("Email is already in use.", nameof(request));
                }
            }

            string passwordToStore = string.IsNullOrWhiteSpace(request.Password)
                ? existing.Password
                : _passwordHasher.HashPassword(request.Password);

            var updated = new Users
            {
                UID = authenticatedUserId,
                Name = request.Name.Trim(),
                Email = normalizedEmail,
                Password = passwordToStore,
                PhoneNo = phoneNo,
                IsActive = existing.IsActive,
                Role = existing.Role
            };

            await _repository.UpdateUser(updated).ConfigureAwait(false);
            return true;
        }

        private static string ValidatePhoneNo(string? phoneNo, string paramName)
        {
            string trimmed = (phoneNo ?? string.Empty).Trim();
            if (trimmed.Length > MaxPhoneNoLength)
            {
                throw new ArgumentException(
                    $"Phone number must not exceed {MaxPhoneNoLength} characters.",
                    paramName);
            }

            return trimmed;
        }

        private static UserResponseDto MapToDto(Users user) => new()
        {
            UID = user.UID,
            Name = user.Name,
            Email = user.Email,
            PhoneNo = user.PhoneNo ?? string.Empty,
            IsActive = user.IsActive,
            Role = string.IsNullOrWhiteSpace(user.Role) ? "Member" : user.Role
        };
    }
}
