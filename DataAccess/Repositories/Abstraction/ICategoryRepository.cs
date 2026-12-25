using DataAccess.Models;

namespace DataAccess.Repositories.Abstraction
{
    public interface ICategoryRepository
    {
        Task<List<Category>> GetCategories(bool includeInactive = false);
        Task<Category?> GetCategoryById(int categoryId);
        Task<int> CreateCategory(string name, string? description);
        Task<int> UpdateCategory(int categoryId, string name, string? description, bool isActive);
        Task<int> DeleteCategory(int categoryId);
    }
}
