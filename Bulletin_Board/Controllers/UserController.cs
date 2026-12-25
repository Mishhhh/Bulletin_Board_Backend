using Bulletin_Board.Auth;
using Bussiness_Layer.Abstraction;
using Bussiness_Layer.DTOs;
using DataAccess.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bulletin_Board.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class UserController : ControllerBase
    {
        private readonly IUserManager _userManager;
        private readonly IJwtTokenService _jwtTokenService;

        public UserController(IUserManager userManager, IJwtTokenService jwtTokenService)
        {
            _userManager = userManager;
            _jwtTokenService = jwtTokenService;
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<ActionResult<List<UserResponseDto>>> GetUser()
        {
            var result = await _userManager.GetAllUserInfo().ConfigureAwait(false);
            return Ok(result);
        }

        [AllowAnonymous]
        [HttpPost]
        public async Task<ActionResult> RegisterUser(RegisterUserRequestDto user)
        {
            bool created = await _userManager.RegisterUser(user).ConfigureAwait(false);
            if (!created)
            {
                return Conflict("An account with this email already exists.");
            }

            return Ok();
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("/UserEmails")]
        public async Task<ActionResult<List<UserResponseDto>>> GetUserByEmailId()
        {
            var result = await _userManager.GetUserByEmailId().ConfigureAwait(false);
            return Ok(result);
        }

        [Authorize]
        [HttpPut]
        public async Task<ActionResult> UpdateUser(UpdateUserRequestDto user)
        {
            int claimUid = User.GetUserId();
            if (user.UID.HasValue && user.UID.Value != claimUid)
            {
                return Forbid();
            }

            try
            {
                bool updated = await _userManager.UpdateUsers(claimUid, user).ConfigureAwait(false);
                if (!updated)
                {
                    return NotFound();
                }

                return Ok();
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
        }

        [Authorize]
        [HttpDelete]
        public async Task<ActionResult> DeleteUsers(int UID)
        {
            int claimUid = User.GetUserId();
            if (UID != claimUid)
            {
                return Forbid();
            }

            int deleted = await _userManager.DeleteUser(claimUid, UID).ConfigureAwait(false);
            if (deleted == 0)
            {
                return NotFound();
            }

            return Ok();
        }

        [AllowAnonymous]
        [HttpPost("Login")]
        public async Task<ActionResult<LoginResponseDto>> Authentication(Login login)
        {
            UserResponseDto? user = await _userManager.Login(login).ConfigureAwait(false);
            if (user is null)
            {
                return Unauthorized();
            }

            TokenResult token = _jwtTokenService.CreateToken(user.UID, user.Name, user.Email, user.Role);
            var response = new LoginResponseDto
            {
                UID = user.UID,
                Name = user.Name,
                Email = user.Email,
                Role = user.Role,
                Token = token.Token,
                ExpiresAtUtc = token.ExpiresAtUtc
            };

            return Ok(response);
        }

        [AllowAnonymous]
        [HttpGet("Name")]
        public async Task<ActionResult<List<UserName>>> GetUserName()
        {
            var result = await _userManager.GetUserName().ConfigureAwait(false);
            return Ok(result);
        }
    }
}
