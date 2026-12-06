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
    public class ProductController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public ProductController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: api/Product
        [Authorize(Roles = "Admin,Staff")]
        [HttpGet]
        public async Task<IActionResult> GetProducts()
        {
            var products = await _context.Products.ToListAsync();
            return Ok(products);
        }
        // GET: api/Product/search?keyword=milo
        [Authorize(Roles = "Admin,Staff")]
        [HttpGet("search")]
        public async Task<IActionResult> SearchProducts(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
            {
                var allProducts = await _context.Products.ToListAsync();
                return Ok(allProducts);
            }

            var products = await _context.Products
                .Where(p => p.Name.Contains(keyword) || p.Size.Contains(keyword))
                .ToListAsync();

            return Ok(products);
        }
        // GET: api/Product/5
        [Authorize(Roles = "Admin,Staff")]
        [HttpGet("{id}")]
        public async Task<IActionResult> GetProduct(int id)
        {
            var product = await _context.Products.FirstOrDefaultAsync(row => row.Id == id);

            if (product == null)
                return NotFound("Product not found.");

            return Ok(product);
        }

        // Removes extra spaces: "  Soft   Drinks " -> "Soft Drinks"
        private static string CleanText(string? text) =>
            string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        // Makes sure the same category/unit is never saved two ways ("snacks" and "Snacks").
        // The category must be a saved one; the unit reuses the spelling of another product.
        private async Task<IActionResult?> NormalizeProductAsync(ProductDTO dto, int? ignoreId = null)
        {
            dto.Name = CleanText(dto.Name);
            var category = CleanText(dto.Category);
            var unit = CleanText(dto.Unit);

            if (dto.Name.Length == 0)
                return BadRequest("Product name is required.");

            if (category.Length == 0 || category.Length > 30)
                return BadRequest("Category is required (up to 30 characters).");

            if (unit.Length == 0 || unit.Length > 30)
                return BadRequest("Unit is required (up to 30 characters).");

            var lowerCategory = category.ToLower();
            var lowerUnit = unit.ToLower();

            // The category must be one the Admin saved in Categories (any letter case is fine)
            var knownCategory = await _context.Categories
                .Where(c => c.Name.ToLower() == lowerCategory)
                .Select(c => c.Name)
                .FirstOrDefaultAsync();

            if (knownCategory == null)
                return BadRequest("Please choose a category from the list. The Admin can add new categories in Categories.");

            var knownUnit = await _context.Products
                .Where(p => p.Unit.ToLower() == lowerUnit)
                .Select(p => p.Unit)
                .FirstOrDefaultAsync();

            // Size is optional, but if it is typed it must be a number and a unit:
            // 24g, 300g, 1L, 500ml ... "24 g" and "24G" are saved as "24g", "1 l" as "1L".
            var size = CleanText(dto.Size);

            if (size.Length > 0)
            {
                var sizeMatch = System.Text.RegularExpressions.Regex.Match(
                    size, @"^(\d+(?:\.\d+)?)\s*(mg|g|kg|ml|l|oz|lb)$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                if (!sizeMatch.Success || decimal.Parse(sizeMatch.Groups[1].Value,
                        System.Globalization.CultureInfo.InvariantCulture) <= 0)
                {
                    return BadRequest("Size must be a number and a unit, for example 24g, 300g, 1L or 500ml. Do not use pieces, the stock already counts them.");
                }

                var sizeUnit = sizeMatch.Groups[2].Value.ToLower();

                size = sizeMatch.Groups[1].Value + (sizeUnit == "l" ? "L" : sizeUnit);
            }

            dto.Size = size;

            // Other products that have the same name (for example Milo 24g and Milo 300g)
            var nameKey = dto.Name.Replace(" ", "").ToLower();
            var sameName = await _context.Products
                .Where(p => p.Id != (ignoreId ?? 0) &&
                            p.Name.Replace(" ", "").ToLower() == nameKey)
                .ToListAsync();

            if (sameName.Count > 0)
            {
                // Same name = same kind of product, so it must be in the same category
                var otherCategory = sameName[0].Category;
                if (!sameName.Any(p => p.Category.ToLower() == lowerCategory))
                {
                    return Conflict($"{sameName[0].Name} is already in the \"{otherCategory}\" category. " +
                                    "Products with the same name must use the same category.");
                }

                if (size.Length == 0)
                    return BadRequest($"Add a size to tell this {sameName[0].Name} apart from the other one.");

                if (sameName.Any(p => p.Size.Replace(" ", "").ToLower() == size.ToLower()))
                    return Conflict($"{dto.Name} {size} already exists.");
            }

            dto.Category = knownCategory;
            dto.Unit = knownUnit ?? lowerUnit;

            return null;
        }

        // POST: api/Product
        [Authorize(Roles = "Admin,Staff")]
        [HttpPost]
        public async Task<IActionResult> AddProduct(ProductDTO dto)
        {
            if (dto.Price < 0 || dto.Stock < 0)
                return BadRequest("Price and stock cannot be negative.");

            var labelProblem = await NormalizeProductAsync(dto);
            if (labelProblem != null) return labelProblem;

            var product = new Product
            {
                Name = dto.Name,
                Category = dto.Category,
                Price = dto.Price,
                Stock = dto.Stock,
                Unit = dto.Unit,
                Size = dto.Size,
                IsActive = true
            };

            _context.Products.Add(product);
            await _context.SaveChangesAsync();

            return Ok(product);
        }

        // PUT: api/Product/5
        [Authorize(Roles = "Admin,Staff")]
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateProduct(int id, ProductDTO dto)
        {
            var product = await _context.Products.FirstOrDefaultAsync(row => row.Id == id);

            if (product == null)
                return NotFound("Product not found.");

            if (dto.Price < 0 || dto.Stock < 0)
                return BadRequest("Price and stock cannot be negative.");

            var labelProblem = await NormalizeProductAsync(dto, id);
            if (labelProblem != null) return labelProblem;

            product.Name = dto.Name;
            product.Category = dto.Category;
            product.Price = dto.Price;
            product.Stock = dto.Stock;
            product.Unit = dto.Unit;
            product.Size = dto.Size;
            await _context.SaveChangesAsync();

            return Ok(product);
        }
        // POST: api/Product/5/restock
        [Authorize(Roles = "Admin,Staff")]
        [HttpPost("{id}/restock")]
        public async Task<IActionResult> RestockProduct(int id, RestockDTO dto)
        {
            var product = await _context.Products.FirstOrDefaultAsync(row => row.Id == id);

            if (product == null)
                return NotFound("Product not found.");

            if (dto.Quantity <= 0)
                return BadRequest("Quantity must be greater than zero.");

            product.Stock += dto.Quantity;

            await _context.SaveChangesAsync();

            return Ok(product);
        }
        // DELETE: api/Product/5
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteProduct(int id)
        {
            var product = await _context.Products.FirstOrDefaultAsync(row => row.Id == id);

            if (product == null)
                return NotFound("Product not found.");

            var usedInSales = await _context.SaleItems.AnyAsync(si => si.ProductId == id);

            if (usedInSales)
                return BadRequest("Cannot delete a product that is already in sales records.");

            _context.Products.Remove(product);
            await _context.SaveChangesAsync();

            return Ok("Product deleted successfully.");
        }
    }
}