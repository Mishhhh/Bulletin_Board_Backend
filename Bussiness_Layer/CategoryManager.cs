using Bussiness_Layer.Abstraction;
using Bussiness_Layer.DTOs;
using DataAccess.Models;
using DataAccess.Repositories.Abstraction;

namespace Bussiness_Layer
{
    public class CategoryManager : ICategoryManager
    {
        private const int MaxNameLength = 100;
        private const int MaxDescriptionLength = 300;
        private readonly ICategoryRepository _categoryRepository;

        public CategoryManager(ICategoryRepository categoryRepository)
        {
            _categoryRepository = categoryRepository;
        }

        public async Task<List<Category>> GetCategories(bool includeInactive = false)
        {
            return await _categoryRepository.GetCategories(includeInactive).ConfigureAwait(false);
        }

        public async Task<Category?> GetCategoryById(int categoryId)
        {
            return await _categoryRepository.GetCategoryById(categoryId).ConfigureAwait(false);
        }

        public async Task<int> CreateCategory(CreateCategoryRequestDto request)
        {
            if (request is null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            string name = ValidateName(request.Name, nameof(request));
            string? description = ValidateDescription(request.Description, nameof(request));

            return await _categoryRepository.CreateCategory(name, description).ConfigureAwait(false);
        }

        public async Task<int> UpdateCategory(int categoryId, UpdateCategoryRequestDto request)
        {
            if (request is null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            string name = ValidateName(request.Name, nameof(request));
            string? description = ValidateDescription(request.Description, nameof(request));

            return await _categoryRepository
                .UpdateCategory(categoryId, name, description, request.IsActive)
                .ConfigureAwait(false);
        }

        public async Task<int> DeleteCategory(int categoryId)
        {
            return await _categoryRepository.DeleteCategory(categoryId).ConfigureAwait(false);
        }

        private static string ValidateName(string name, string paramName)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Category name is required.", paramName);
            }

            string trimmed = name.Trim();
            if (trimmed.Length > MaxNameLength)
            {
                throw new ArgumentException(
                    $"Category name must not exceed {MaxNameLength} characters.",
                    paramName);
            }

            return trimmed;
        }

        private static string? ValidateDescription(string? description, string paramName)
        {
            if (string.IsNullOrWhiteSpace(description))
            {
                return null;
            }

            string trimmed = description.Trim();
            if (trimmed.Length > MaxDescriptionLength)
            {
                throw new ArgumentException(
                    $"Category description must not exceed {MaxDescriptionLength} characters.",
                    paramName);
            }

            return trimmed;
        }
    }
}
