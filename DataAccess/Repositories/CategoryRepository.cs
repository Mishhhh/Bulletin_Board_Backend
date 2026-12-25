using DataAccess.DBContext;
using DataAccess.Models;
using DataAccess.Repositories.Abstraction;

namespace DataAccess.Repositories
{
    public class CategoryRepository : ICategoryRepository
    {
        private readonly IDatabaseContext _dbContext;

        public CategoryRepository(IDatabaseContext databaseContext)
        {
            _dbContext = databaseContext;
        }

        public async Task<List<Category>> GetCategories(bool includeInactive = false)
        {
            const string sql = @"SELECT c.CategoryId, c.Name, c.Description, c.IsActive, c.CreatedAt,
       COUNT(p.PID) AS PostCount
FROM dbo.Categories AS c
LEFT JOIN dbo.Posts AS p
    ON (p.CategoryId = c.CategoryId OR (p.CategoryId IS NULL AND p.Category = c.Name))
   AND p.IsApproved = 1
WHERE (@IncludeInactive = 1 OR c.IsActive = 1)
GROUP BY c.CategoryId, c.Name, c.Description, c.IsActive, c.CreatedAt
ORDER BY c.Name ASC";

            var result = await _dbContext.ExecuteCommand<Category>(
                sql,
                new { IncludeInactive = includeInactive ? 1 : 0 }).ConfigureAwait(false);
            return result.ToList();
        }

        public async Task<Category?> GetCategoryById(int categoryId)
        {
            const string sql = @"SELECT c.CategoryId, c.Name, c.Description, c.IsActive, c.CreatedAt,
       COUNT(p.PID) AS PostCount
FROM dbo.Categories AS c
LEFT JOIN dbo.Posts AS p
    ON (p.CategoryId = c.CategoryId OR (p.CategoryId IS NULL AND p.Category = c.Name))
   AND p.IsApproved = 1
WHERE c.CategoryId = @CategoryId
GROUP BY c.CategoryId, c.Name, c.Description, c.IsActive, c.CreatedAt";

            var result = await _dbContext.ExecuteCommand<Category>(
                sql,
                new { CategoryId = categoryId }).ConfigureAwait(false);
            return result.FirstOrDefault();
        }

        public async Task<int> CreateCategory(string name, string? description)
        {
            const string sql = @"INSERT INTO dbo.Categories (Name, Description)
OUTPUT INSERTED.CategoryId
VALUES (@Name, @Description)";

            var result = await _dbContext.ExecuteCommand<int>(
                sql,
                new { Name = name, Description = description }).ConfigureAwait(false);
            return result.FirstOrDefault();
        }

        public async Task<int> UpdateCategory(int categoryId, string name, string? description, bool isActive)
        {
            const string sql = @"UPDATE dbo.Categories
SET Name = @Name,
    Description = @Description,
    IsActive = @IsActive
WHERE CategoryId = @CategoryId";

            return await _dbContext.ExecuteAsync(
                sql,
                new { CategoryId = categoryId, Name = name, Description = description, IsActive = isActive }).ConfigureAwait(false);
        }

        public async Task<int> DeleteCategory(int categoryId)
        {
            const string sql = "DELETE FROM dbo.Categories WHERE CategoryId = @CategoryId";
            return await _dbContext.ExecuteAsync(
                sql,
                new { CategoryId = categoryId }).ConfigureAwait(false);
        }
    }
}
