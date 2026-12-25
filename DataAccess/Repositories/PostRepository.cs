using Dapper;
using DataAccess.DBContext;
using DataAccess.Models;
using DataAccess.Repositories.Abstraction;
using System.Data;

namespace DataAccess.Repositories
{
    public class PostRepository : IPostRepository
    {
        private readonly IDatabaseContext _dbContext;

        public PostRepository(IDatabaseContext databaseContext)
        {
            _dbContext = databaseContext;
        }

        public async Task<int> AddPosts(Posts posts)
        {
            var result = await _dbContext.ExecuteCommand<int>(
                "dbo.AddPost",
                new { posts.PostDetails, posts.PostTitle, posts.UID, posts.Category, posts.ImageUrl },
                CommandType.StoredProcedure).ConfigureAwait(false);
            return result.FirstOrDefault();
        }

        public async Task<int> DeletePosts(int PID)
        {
            return await _dbContext.ExecuteAsync(
                "dbo.DeletePost",
                new { PID },
                CommandType.StoredProcedure).ConfigureAwait(false);
        }

        public async Task<List<Posts>> GetAllPosts(int limit, int page)
        {
            if (limit < 1 || limit > 100)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be between 1 and 100.");
            }

            if (page < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(page), page, "Page must be at least 1.");
            }

            int offset = checked((page - 1) * limit);
            var result = await _dbContext.ExecuteCommand<Posts>(
                "dbo.GetPosts",
                new { limit, offset },
                CommandType.StoredProcedure).ConfigureAwait(false);
            return result.ToList();
        }

        public async Task<List<Posts>> GetCategories()
        {
            var result = await _dbContext.ExecuteCommand<Posts>(
                "dbo.GetCategories",
                null,
                CommandType.StoredProcedure).ConfigureAwait(false);
            return result.ToList();
        }

        public async Task<List<Posts>> GetPostByCategory(string category)
        {
            const string sql = @"SELECT p.PID, p.UID, p.PostTitle, p.PostDetails, COALESCE(l.LikeCount, 0) AS Likes,
       p.PostViews, p.Category, p.CategoryId, p.TimeStamp, p.IsApproved, p.ImageUrl
FROM Posts AS p
LEFT JOIN (SELECT PID, COUNT(*) AS LikeCount FROM Likes GROUP BY PID) AS l ON l.PID = p.PID
WHERE p.Category = @Category
ORDER BY p.TimeStamp DESC, p.PID DESC";
            var result = await _dbContext.ExecuteCommand<Posts>(sql, new { Category = category }).ConfigureAwait(false);
            return result.ToList();
        }

        public async Task<Posts?> GetPost(int PID)
        {
            var result = await _dbContext.ExecuteCommand<Posts>(
                "dbo.GetPost",
                new { PID },
                CommandType.StoredProcedure).ConfigureAwait(false);
            return result.FirstOrDefault();
        }

        public async Task UpdateLikes(int PID, int UID)
        {
            const string sql = "INSERT INTO Likes (UID, PID) VALUES (@UID, @PID)";
            await _dbContext.ExecuteAsync(sql, new { UID, PID }).ConfigureAwait(false);
        }

        public async Task<int> RemoveLike(int PID, int UID)
        {
            const string sql = "DELETE FROM Likes WHERE PID = @PID AND UID = @UID";
            return await _dbContext.ExecuteAsync(sql, new { PID, UID }).ConfigureAwait(false);
        }

        public async Task<PostLikeSummary> GetLikeSummary(int PID, int? currentUserId)
        {
            const string sql = @"SELECT @PID AS PID,
       COUNT(*) AS LikeCount,
       CAST(CASE WHEN @CurrentUserId IS NOT NULL AND MAX(CASE WHEN UID = @CurrentUserId THEN 1 ELSE 0 END) = 1 THEN 1 ELSE 0 END AS BIT) AS HasLiked
FROM Likes
WHERE PID = @PID";
            var result = await _dbContext.ExecuteCommand<PostLikeSummary>(
                sql,
                new { PID, CurrentUserId = currentUserId }).ConfigureAwait(false);
            return result.FirstOrDefault() ?? new PostLikeSummary { PID = PID };
        }

        public async Task<int> IncrementPostViews(int PID)
        {
            return await _dbContext.ExecuteAsync(
                "dbo.IncrementPostViews",
                new { PID },
                CommandType.StoredProcedure).ConfigureAwait(false);
        }

        public async Task<PagedResult<Posts>> SearchPosts(
            string? query,
            string? category,
            string? sort,
            int limit,
            int page,
            bool includeUnapproved = false)
        {
            if (limit < 1 || limit > 100)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be between 1 and 100.");
            }

            if (page < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(page), page, "Page must be at least 1.");
            }

            int offset = checked((page - 1) * limit);
            string? normalizedQuery = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
            string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            int includeUnapprovedFlag = includeUnapproved ? 1 : 0;

            string orderByClause = (sort?.Trim().ToLowerInvariant()) switch
            {
                "oldest" => "p.TimeStamp ASC, p.PID ASC",
                "popular" => "COALESCE(l.LikeCount, 0) DESC, p.TimeStamp DESC, p.PID DESC",
                "views" => "p.PostViews DESC, p.TimeStamp DESC, p.PID DESC",
                _ => "p.TimeStamp DESC, p.PID DESC"
            };

            const string countSql = @"SELECT COUNT(*)
FROM Posts AS p
WHERE (@IncludeUnapproved = 1 OR p.IsApproved = 1)
  AND (@Query IS NULL OR p.PostTitle LIKE '%' + @Query + '%' OR p.PostDetails LIKE '%' + @Query + '%')
  AND (@Category IS NULL OR p.Category = @Category)";

            string itemsSql = $@"SELECT p.PID, p.UID, p.PostTitle, p.PostDetails, COALESCE(l.LikeCount, 0) AS Likes,
       p.PostViews, p.Category, p.CategoryId, p.TimeStamp, p.IsApproved, p.ImageUrl
FROM Posts AS p
LEFT JOIN (SELECT PID, COUNT(*) AS LikeCount FROM Likes GROUP BY PID) AS l ON l.PID = p.PID
WHERE (@IncludeUnapproved = 1 OR p.IsApproved = 1)
  AND (@Query IS NULL OR p.PostTitle LIKE '%' + @Query + '%' OR p.PostDetails LIKE '%' + @Query + '%')
  AND (@Category IS NULL OR p.Category = @Category)
ORDER BY {orderByClause}
OFFSET @Offset ROWS FETCH NEXT @Limit ROWS ONLY";

            var filterParams = new
            {
                IncludeUnapproved = includeUnapprovedFlag,
                Query = normalizedQuery,
                Category = normalizedCategory
            };

            var countResult = await _dbContext.ExecuteCommand<int>(countSql, filterParams).ConfigureAwait(false);
            int totalCount = countResult.FirstOrDefault();

            var itemsResult = await _dbContext.ExecuteCommand<Posts>(
                itemsSql,
                new
                {
                    IncludeUnapproved = includeUnapprovedFlag,
                    Query = normalizedQuery,
                    Category = normalizedCategory,
                    Offset = offset,
                    Limit = limit
                }).ConfigureAwait(false);

            return new PagedResult<Posts>
            {
                Items = itemsResult.ToList(),
                TotalCount = totalCount,
                Page = page,
                Limit = limit,
                TotalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)limit)
            };
        }

        public async Task<int> SetPostApproval(int PID, int isApproved)
        {
            const string sql = "UPDATE dbo.Posts SET IsApproved = @IsApproved WHERE PID = @PID";
            return await _dbContext.ExecuteAsync(sql, new { PID, IsApproved = isApproved }).ConfigureAwait(false);
        }

        public async Task UpdatePost(Posts[] post)
        {
            if (post is null)
            {
                throw new ArgumentNullException(nameof(post));
            }

            if (post.Length == 0)
            {
                return;
            }

            const string sql = "UPDATE Posts SET PostTitle = @PostTitle, PostDetails = @PostDetails, Category = @Category, TimeStamp = SYSUTCDATETIME() WHERE PID = @PID AND UID = @UID";
            await _dbContext.ExecuteInTransactionAsync(async (connection, transaction) =>
            {
                foreach (var item in post)
                {
                    await connection.ExecuteAsync(
                        sql,
                        new { item.PostTitle, item.PostDetails, item.Category, item.PID, item.UID },
                        transaction).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }

        //public async Task Addimage(Posts posts)
        //{
        //    string sql = "insert into Posts (ImageUrl) values (@ImageUrl)";
        //    await _dbContext.ExecuteCommand<Posts>(sql, posts);
            
        //}
    }
}
