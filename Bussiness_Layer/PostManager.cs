using Bussiness_Layer.Abstraction;
using DataAccess.Models;
using DataAccess.Repositories.Abstraction;

namespace Bussiness_Layer
{
    public class PostManager : IPostManager
    {
        private const int MaxCategoryLength = 100;
        private readonly IPostRepository _postRepository;

        public PostManager(IPostRepository repository)
        {
            _postRepository = repository;
        }

        public async Task<int> AddPosts(Posts posts)
        {
            if (posts is null)
            {
                throw new ArgumentNullException(nameof(posts));
            }

            if (string.IsNullOrWhiteSpace(posts.PostTitle))
            {
                throw new ArgumentException("Post title is required.", nameof(posts));
            }

            if (string.IsNullOrWhiteSpace(posts.PostDetails))
            {
                throw new ArgumentException("Post details are required.", nameof(posts));
            }

            if (string.IsNullOrWhiteSpace(posts.Category))
            {
                throw new ArgumentException("Category is required.", nameof(posts));
            }

            string trimmedCategory = posts.Category.Trim();
            if (trimmedCategory.Length > MaxCategoryLength)
            {
                throw new ArgumentException(
                    $"Category must not exceed {MaxCategoryLength} characters.",
                    nameof(posts));
            }

            posts.Category = trimmedCategory;

            return await _postRepository.AddPosts(posts).ConfigureAwait(false);
        }

        public async Task<int> DeletePosts(int PID)
        {
            return await _postRepository.DeletePosts(PID).ConfigureAwait(false);
        }

        public async Task<List<Posts>> GetAllPosts(int limit, int page)
        {
            ValidatePagination(limit, page);
            return await _postRepository.GetAllPosts(limit, page).ConfigureAwait(false);
        }

        public async Task<List<Posts>> GetCategories()
        {
            return await _postRepository.GetCategories().ConfigureAwait(false);
        }

        public async Task<Posts?> GetPost(int PID)
        {
            return await _postRepository.GetPost(PID).ConfigureAwait(false);
        }

        public async Task<List<Posts>> GetPostByCategory(string category)
        {
            if (string.IsNullOrWhiteSpace(category))
            {
                throw new ArgumentException("Category is required.", nameof(category));
            }

            return await _postRepository.GetPostByCategory(category.Trim()).ConfigureAwait(false);
        }

        public async Task UpdateLikes(int PID, int UID)
        {
            await _postRepository.UpdateLikes(PID, UID).ConfigureAwait(false);
        }

        public async Task<int> RemoveLike(int PID, int UID)
        {
            return await _postRepository.RemoveLike(PID, UID).ConfigureAwait(false);
        }

        public async Task<PostLikeSummary> GetLikeSummary(int PID, int? currentUserId)
        {
            return await _postRepository.GetLikeSummary(PID, currentUserId).ConfigureAwait(false);
        }

        public async Task<int> IncrementPostViews(int PID)
        {
            return await _postRepository.IncrementPostViews(PID).ConfigureAwait(false);
        }

        public async Task<PagedResult<Posts>> SearchPosts(
            string? query,
            string? category,
            string? sort,
            int limit,
            int page,
            bool includeUnapproved = false)
        {
            ValidatePagination(limit, page);
            string? trimmedQuery = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
            string? trimmedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            string? trimmedSort = string.IsNullOrWhiteSpace(sort) ? null : sort.Trim();

            return await _postRepository
                .SearchPosts(trimmedQuery, trimmedCategory, trimmedSort, limit, page, includeUnapproved)
                .ConfigureAwait(false);
        }

        public async Task<int> SetPostApproval(int PID, bool isApproved)
        {
            return await _postRepository.SetPostApproval(PID, isApproved ? 1 : 0).ConfigureAwait(false);
        }

        public async Task UpdatePost(int authenticatedUserId, Posts[] posts)
        {
            if (posts is null || posts.Length == 0)
            {
                throw new ArgumentException("At least one post is required.", nameof(posts));
            }

            foreach (Posts item in posts)
            {
                if (item is null)
                {
                    throw new ArgumentException("Post items must not be null.", nameof(posts));
                }

                Posts? existing = await _postRepository.GetPost(item.PID).ConfigureAwait(false);
                if (existing is null)
                {
                    throw new KeyNotFoundException($"Post {item.PID} was not found.");
                }

                if (existing.UID != authenticatedUserId)
                {
                    throw new UnauthorizedAccessException("Cannot update another user's post.");
                }

                item.UID = authenticatedUserId;
            }

            await _postRepository.UpdatePost(posts).ConfigureAwait(false);
        }

        private static void ValidatePagination(int limit, int page)
        {
            if (limit < 1 || limit > 100)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be between 1 and 100.");
            }

            if (page < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(page), "Page must be at least 1.");
            }
        }
    }
}
