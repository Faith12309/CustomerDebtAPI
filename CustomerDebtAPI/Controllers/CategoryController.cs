using CustomerDebtAPI.Data;
using CustomerDebtAPI.DTOs;
using CustomerDebtAPI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CustomerDebtAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class CategoryController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public CategoryController(ApplicationDbContext context)
        {
            _context = context;
        }

        // Removes extra spaces: "  Soft   Drinks " -> "Soft Drinks"
        private static string CleanText(string? text) =>
            string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        // GET: api/Category  (Admin and Staff: Staff only need the list for the Add product form)
        [Authorize(Roles = "Admin,Staff")]
        [HttpGet]
        public async Task<IActionResult> GetCategories()
        {
            var categories = await _context.Categories
                .OrderBy(c => c.Name)
                .Select(c => new
                {
                    c.Id,
                    c.Name,
                    ProductCount = _context.Products.Count(p => p.Category == c.Name)
                })
                .ToListAsync();

            return Ok(categories);
        }

        // POST: api/Category  (Admin only)
        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> AddCategory(CategoryDTO dto)
        {
            var name = CleanText(dto.Name);

            if (name.Length == 0 || name.Length > 30)
                return BadRequest("Category name is required (up to 30 characters).");

            var lower = name.ToLower();

            if (await _context.Categories.AnyAsync(c => c.Name.ToLower() == lower))
                return Conflict($"The category \"{name}\" already exists.");

            var category = new Category { Name = name };

            _context.Categories.Add(category);
            await _context.SaveChangesAsync();

            return Ok(new { category.Id, category.Name, ProductCount = 0 });
        }

        // PUT: api/Category/5  (Admin only) - renames the category and the products that use it
        [Authorize(Roles = "Admin")]
        [HttpPut("{id}")]
        public async Task<IActionResult> RenameCategory(int id, CategoryDTO dto)
        {
            var category = await _context.Categories.FirstOrDefaultAsync(row => row.Id == id);

            if (category == null)
                return NotFound("Category not found.");

            var name = CleanText(dto.Name);

            if (name.Length == 0 || name.Length > 30)
                return BadRequest("Category name is required (up to 30 characters).");

            var lower = name.ToLower();

            if (await _context.Categories.AnyAsync(c => c.Id != id && c.Name.ToLower() == lower))
                return Conflict($"The category \"{name}\" already exists.");

            var oldName = category.Name;

            var products = await _context.Products
                .Where(p => p.Category == oldName)
                .ToListAsync();

            foreach (var product in products)
                product.Category = name;

            category.Name = name;

            // One save = the category and its products change together, or not at all
            await _context.SaveChangesAsync();

            return Ok(new { category.Id, category.Name, ProductCount = products.Count });
        }

        // DELETE: api/Category/5  (Admin only) - blocked while products still use it
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            var category = await _context.Categories.FirstOrDefaultAsync(row => row.Id == id);

            if (category == null)
                return NotFound("Category not found.");

            var inUse = await _context.Products.CountAsync(p => p.Category == category.Name);

            if (inUse > 0)
            {
                return BadRequest(
                    $"Cannot delete \"{category.Name}\" because {inUse} " +
                    (inUse == 1 ? "product still uses" : "products still use") +
                    " it. Move those products to another category first.");
            }

            _context.Categories.Remove(category);
            await _context.SaveChangesAsync();

            return Ok("Category deleted successfully.");
        }
    }
}
