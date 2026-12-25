using Bussiness_Layer.Abstraction;
using DataAccess.Models;
using DataAccess.Repositories.Abstraction;

namespace Bussiness_Layer
{
    public class CommentManager : ICommentManager
    {
        private readonly ICommentRepository _commentRepo;

        public CommentManager(ICommentRepository commentRepository)
        {
            _commentRepo = commentRepository;
        }

        public async Task AddComment(int authenticatedUserId, Comments[] comments)
        {
            if (comments is null || comments.Length == 0)
            {
                throw new ArgumentException("At least one comment is required.", nameof(comments));
            }

            foreach (Comments item in comments)
            {
                if (item is null)
                {
                    throw new ArgumentException("Comment items must not be null.", nameof(comments));
                }

                item.UID = authenticatedUserId;
            }

            await _commentRepo.AddComment(comments).ConfigureAwait(false);
        }

        public async Task<int> DeleteComment(int CID, int PID, int authenticatedUserId)
        {
            return await _commentRepo.DeleteComment(CID, PID, authenticatedUserId).ConfigureAwait(false);
        }

        public async Task<List<Comments>> GetAllComments()
        {
            return await _commentRepo.GetAllComments().ConfigureAwait(false);
        }

        public async Task<List<Comments>> GetComment(int PID)
        {
            return await _commentRepo.GetComment(PID).ConfigureAwait(false);
        }

        public async Task UpdateComment(int authenticatedUserId, Comments[] comments)
        {
            if (comments is null || comments.Length == 0)
            {
                throw new ArgumentException("At least one comment is required.", nameof(comments));
            }

            foreach (Comments item in comments)
            {
                if (item is null)
                {
                    throw new ArgumentException("Comment items must not be null.", nameof(comments));
                }

                Comments? existing = await _commentRepo.GetCommentById(item.CID).ConfigureAwait(false);
                if (existing is null)
                {
                    throw new KeyNotFoundException($"Comment {item.CID} was not found.");
                }

                if (existing.UID != authenticatedUserId)
                {
                    throw new UnauthorizedAccessException("Cannot update another user's comment.");
                }

                item.UID = authenticatedUserId;
            }

            await _commentRepo.UpdateComment(comments).ConfigureAwait(false);
        }
    }
}
