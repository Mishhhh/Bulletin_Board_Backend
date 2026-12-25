using Bussiness_Layer.Abstraction;
using Bussiness_Layer.DTOs;
using DataAccess.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Bulletin_Board.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CategoryController : ControllerBase
    {
        private readonly ICategoryManager _categoryManager;

        public CategoryController(ICategoryManager categoryManager)
        {
            _categoryManager = categoryManager;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<List<Category>>> GetCategories()
        {
            var result = await _categoryManager.GetCategories(includeInactive: false).ConfigureAwait(false);
            return Ok(result);
        }

        [AllowAnonymous]
        [HttpGet("{id:int}")]
        public async Task<ActionResult<Category>> GetCategoryById(int id)
        {
            Category? category = await _categoryManager.GetCategoryById(id).ConfigureAwait(false);
            if (category is null)
            {
                return NotFound();
            }

            return Ok(category);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<ActionResult> CreateCategory(CreateCategoryRequestDto request)
        {
            try
            {
                int categoryId = await _categoryManager.CreateCategory(request).ConfigureAwait(false);
                return CreatedAtAction(nameof(GetCategoryById), new { id = categoryId }, new { categoryId });
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                return Conflict("A category with this name already exists.");
            }
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("{id:int}")]
        public async Task<ActionResult> UpdateCategory(int id, UpdateCategoryRequestDto request)
        {
            try
            {
                int updated = await _categoryManager.UpdateCategory(id, request).ConfigureAwait(false);
                if (updated == 0)
                {
                    return NotFound();
                }

                return Ok();
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                return Conflict("A category with this name already exists.");
            }
        }

        [Authorize(Roles = "Admin")]
        [HttpDelete("{id:int}")]
        public async Task<ActionResult> DeleteCategory(int id)
        {
            try
            {
                int deleted = await _categoryManager.DeleteCategory(id).ConfigureAwait(false);
                if (deleted == 0)
                {
                    return NotFound();
                }

                return Ok();
            }
            catch (SqlException ex) when (ex.Number == 547)
            {
                return Conflict("Cannot delete category because it is referenced by existing posts.");
            }
        }
    }
}
