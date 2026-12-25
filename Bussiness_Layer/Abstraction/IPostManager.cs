using DataAccess.Models;

namespace Bussiness_Layer.Abstraction
{
    public interface IPostManager
    {
        Task<List<Posts>> GetAllPosts(int limit, int page);
        Task<Posts?> GetPost(int PID);
        Task<int> AddPosts(Posts posts);
        Task<int> DeletePosts(int PID);
        Task<List<Posts>> GetCategories();
        Task UpdatePost(int authenticatedUserId, Posts[] posts);
        Task UpdateLikes(int PID, int UID);
        Task<int> RemoveLike(int PID, int UID);
        Task<PostLikeSummary> GetLikeSummary(int PID, int? currentUserId);
        Task<int> IncrementPostViews(int PID);
        Task<PagedResult<Posts>> SearchPosts(
            string? query,
            string? category,
            string? sort,
            int limit,
            int page,
            bool includeUnapproved = false);
        Task<int> SetPostApproval(int PID, bool isApproved);
        Task<List<Posts>> GetPostByCategory(string category);
    }
}
