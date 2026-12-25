using Bulletin_Board.Auth;
using Bussiness_Layer.Abstraction;
using Bussiness_Layer.DTOs;
using DataAccess.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Bulletin_Board.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PostController : ControllerBase
    {
        private readonly IPostManager _postManager;

        public PostController(IPostManager manager)
        {
            _postManager = manager;
        }

        [Authorize]
        [HttpPost]
        public async Task<ActionResult> AddPost(Posts posts)
        {
            posts.UID = User.GetUserId();
            posts.IsApproved = 1;

            int pid = await _postManager.AddPosts(posts).ConfigureAwait(false);
            return Ok(new { pid });
        }

        [AllowAnonymous]
        [HttpGet("Post_By_Category")]
        public async Task<ActionResult<List<Posts>>> GetPostByCategory(string Category)
        {
            var result = await _postManager.GetPostByCategory(Category).ConfigureAwait(false);
            return Ok(result);
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<Posts>>> GetAllPosts(int Limit, int page)
        {
            var result = await _postManager.GetAllPosts(Limit, page).ConfigureAwait(false);
            return Ok(result);
        }

        [AllowAnonymous]
        [HttpGet("Search")]
        public async Task<ActionResult<PagedResult<Posts>>> SearchPosts(
            string? q = null,
            string? category = null,
            string? sort = null,
            int limit = 10,
            int page = 1,
            bool includeUnapproved = false)
        {
            bool effectiveIncludeUnapproved = includeUnapproved && User.IsAdmin();
            PagedResult<Posts> result = await _postManager
                .SearchPosts(q, category, sort, limit, page, effectiveIncludeUnapproved)
                .ConfigureAwait(false);
            return Ok(result);
        }

        [AllowAnonymous]
        [HttpGet("/PostDetails")]
        public async Task<ActionResult<Posts>> GetPost(int PID)
        {
            Posts? result = await _postManager.GetPost(PID).ConfigureAwait(false);
            if (result is null)
            {
                return NotFound();
            }

            if (result.IsApproved == 0)
            {
                bool isAuthorizedViewer = User.IsAdmin() ||
                    (User.TryGetUserId(out int viewerUid) && viewerUid == result.UID);
                if (!isAuthorizedViewer)
                {
                    return NotFound();
                }
            }

            int incremented = await _postManager.IncrementPostViews(PID).ConfigureAwait(false);
            if (incremented > 0)
            {
                result.PostViews += 1;
            }

            return Ok(result);
        }

        [AllowAnonymous]
        [HttpGet("/Categories")]
        public async Task<ActionResult<List<Posts>>> GetCategories()
        {
            var result = await _postManager.GetCategories().ConfigureAwait(false);
            return Ok(result);
        }

        [Authorize]
        [HttpPut]
        public async Task<ActionResult> UpdatePost(Posts[] posts)
        {
            int claimUid = User.GetUserId();
            try
            {
                await _postManager.UpdatePost(claimUid, posts).ConfigureAwait(false);
                return Ok();
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
        }

        [Authorize]
        [HttpDelete]
        public async Task<ActionResult> DeletePost(int PID)
        {
            int claimUid = User.GetUserId();
            Posts? existing = await _postManager.GetPost(PID).ConfigureAwait(false);
            if (existing is null)
            {
                return NotFound();
            }

            if (existing.UID != claimUid)
            {
                return Forbid();
            }

            int deleted = await _postManager.DeletePosts(PID).ConfigureAwait(false);
            if (deleted == 0)
            {
                return NotFound();
            }

            return Ok();
        }

        [Authorize]
        [HttpPost("Like")]
        public async Task<ActionResult> UpdateLikes(int PID, int UID = 0)
        {
            _ = UID;
            int claimUid = User.GetUserId();

            try
            {
                await _postManager.UpdateLikes(PID, claimUid).ConfigureAwait(false);
                return Ok();
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                return Conflict("Already liked.");
            }
        }

        [Authorize]
        [HttpDelete("Like")]
        public async Task<ActionResult> RemoveLike(int PID)
        {
            int claimUid = User.GetUserId();
            int deleted = await _postManager.RemoveLike(PID, claimUid).ConfigureAwait(false);
            if (deleted == 0)
            {
                return NotFound();
            }

            return Ok();
        }

        [AllowAnonymous]
        [HttpGet("{pid:int}/Likes")]
        public async Task<ActionResult<PostLikeSummary>> GetLikeSummary(int pid)
        {
            Posts? existing = await _postManager.GetPost(pid).ConfigureAwait(false);
            if (existing is null)
            {
                return NotFound();
            }

            if (existing.IsApproved == 0)
            {
                bool isAuthorizedViewer = User.IsAdmin() ||
                    (User.TryGetUserId(out int viewerUid) && viewerUid == existing.UID);
                if (!isAuthorizedViewer)
                {
                    return NotFound();
                }
            }

            int? currentUserId = User.TryGetUserId(out int uid) ? uid : null;
            PostLikeSummary summary = await _postManager.GetLikeSummary(pid, currentUserId).ConfigureAwait(false);
            return Ok(summary);
        }

        [Authorize(Roles = "Admin")]
        [HttpPatch("{pid:int}/Approval")]
        public async Task<ActionResult> SetPostApproval(int pid, SetPostApprovalRequestDto request)
        {
            int updated = await _postManager.SetPostApproval(pid, request.IsApproved).ConfigureAwait(false);
            if (updated == 0)
            {
                return NotFound();
            }

            return Ok();
        }
    }
}
