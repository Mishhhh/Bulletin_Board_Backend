using Bulletin_Board.Auth;
using Bussiness_Layer.Abstraction;
using DataAccess.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bulletin_Board.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CommentController : ControllerBase
    {
        private readonly ICommentManager _commentManager;

        public CommentController(ICommentManager commentManager)
        {
            _commentManager = commentManager;
        }

        [Authorize]
        [HttpGet]
        public async Task<ActionResult<List<Comments>>> GetAllComments()
        {
            var result = await _commentManager.GetAllComments().ConfigureAwait(false);
            return Ok(result);
        }

        [AllowAnonymous]
        [HttpGet("/commentByPostId")]
        public async Task<ActionResult<List<Comments>>> GetComments(int PID)
        {
            var result = await _commentManager.GetComment(PID).ConfigureAwait(false);
            return Ok(result);
        }

        [Authorize]
        [HttpPost]
        public async Task<ActionResult> AddComment(Comments[] comments)
        {
            int claimUid = User.GetUserId();
            await _commentManager.AddComment(claimUid, comments).ConfigureAwait(false);
            return Ok();
        }

        [Authorize]
        [HttpPut]
        public async Task<ActionResult> UpdateComments(Comments[] comments)
        {
            int claimUid = User.GetUserId();
            try
            {
                await _commentManager.UpdateComment(claimUid, comments).ConfigureAwait(false);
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
        public async Task<ActionResult> DeleteComments(int CID, int PID, int UID = 0)
        {
            int claimUid = User.GetUserId();
            if (UID != 0 && UID != claimUid)
            {
                return Forbid();
            }

            int deleted = await _commentManager.DeleteComment(CID, PID, claimUid).ConfigureAwait(false);
            if (deleted == 0)
            {
                return NotFound();
            }

            return Ok();
        }
    }
}
