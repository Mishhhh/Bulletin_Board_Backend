using Bussiness_Layer.DTOs;
using DataAccess.Models;

namespace Bussiness_Layer.Abstraction
{
    public interface ICategoryManager
    {
        Task<List<Category>> GetCategories(bool includeInactive = false);
        Task<Category?> GetCategoryById(int categoryId);
        Task<int> CreateCategory(CreateCategoryRequestDto request);
        Task<int> UpdateCategory(int categoryId, UpdateCategoryRequestDto request);
        Task<int> DeleteCategory(int categoryId);
    }
}
