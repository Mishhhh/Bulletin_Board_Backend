using DataAccess.Models;

namespace Bussiness_Layer.Abstraction
{
    public interface ICommentManager
    {
        Task<List<Comments>> GetComment(int PID);
        Task<List<Comments>> GetAllComments();
        Task AddComment(int authenticatedUserId, Comments[] comments);
        Task UpdateComment(int authenticatedUserId, Comments[] comments);
        Task<int> DeleteComment(int CID, int PID, int authenticatedUserId);
    }
}
