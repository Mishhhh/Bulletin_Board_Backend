using DataAccess.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DataAccess.Repositories.Abstraction
{
    public interface IPostRepository
    {
        public Task<List<Posts>> GetAllPosts(int limit,int page);
        public Task<Posts?> GetPost(int PID);
        //public Task Addimage(Posts posts);
        public Task<int> AddPosts(Posts posts);
        public Task<int> DeletePosts(int PID);
        public Task<List<Posts>> GetCategories();
        public Task UpdatePost(Posts[] post);
        public Task UpdateLikes(int PID,int UID);
        public Task<int> RemoveLike(int PID, int UID);
        public Task<PostLikeSummary> GetLikeSummary(int PID, int? currentUserId);
        public Task<int> IncrementPostViews(int PID);
        public Task<PagedResult<Posts>> SearchPosts(string? query, string? category, string? sort, int limit, int page, bool includeUnapproved = false);
        public Task<int> SetPostApproval(int PID, int isApproved);
        public Task<List<Posts>> GetPostByCategory(string category);

    }
}
