using CustomerDebtAPI.Data;
using CustomerDebtAPI.DTOs;
using CustomerDebtAPI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Net.Mail;

namespace CustomerDebtAPI.Controllers
{
    // Only the Superadmin (the app owner) can use this. It manages the stores,
    // never the data inside a store.
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Superadmin")]
    public class StoreController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public StoreController(ApplicationDbContext context)
        {
            _context = context;
        }

        private static string CleanText(string? text) =>
            string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        private static bool IsValidEmail(string email)
        {
            try
            {
                var address = new MailAddress(email);
                return address.Address == email;
            }
            catch
            {
                return false;
            }
        }

        // Same password rules as every other account
        private static string? ValidatePassword(string password)
        {
            if (password.Length < 8)
                return "Password must be at least 8 characters long.";

            if (!password.Any(char.IsUpper))
                return "Password must contain at least one uppercase letter.";

            if (!password.Any(char.IsLower))
                return "Password must contain at least one lowercase letter.";

            if (!password.Any(char.IsDigit))
                return "Password must contain at least one number.";

            if (!password.Any(ch => !char.IsLetterOrDigit(ch)))
                return "Password must contain at least one special character (!@#$%^&*).";

            return null;
        }

        // GET: api/Store - every store with its Admin and a few counts
        [HttpGet]
        public async Task<IActionResult> GetStores()
        {
            var stores = await _context.Stores
                .OrderBy(s => s.Name)
                .Select(s => new
                {
                    s.Id,
                    s.Name,
                    s.IsActive,
                    s.CreatedAt,
                    AdminUsername = _context.Users.IgnoreQueryFilters()
                        .Where(u => u.StoreId == s.Id && u.Role == "Admin")
                        .Select(u => u.Username)
                        .FirstOrDefault(),
                    AdminEmail = _context.Users.IgnoreQueryFilters()
                        .Where(u => u.StoreId == s.Id && u.Role == "Admin")
                        .Select(u => u.Email)
                        .FirstOrDefault(),
                    UserCount = _context.Users.IgnoreQueryFilters().Count(u => u.StoreId == s.Id),
                    ProductCount = _context.Products.IgnoreQueryFilters().Count(p => p.StoreId == s.Id),
                    CustomerCount = _context.Customers.IgnoreQueryFilters().Count(c => c.StoreId == s.Id && !c.IsArchived)
                })
                .ToListAsync();

            return Ok(stores);
        }

        // POST: api/Store - a new store together with its first Admin
        [HttpPost]
        public async Task<IActionResult> CreateStore(StoreCreateDTO dto)
        {
            var storeName = CleanText(dto.StoreName);
            var username = dto.AdminUsername?.Trim() ?? "";
            var email = dto.AdminEmail?.Trim() ?? "";
            var password = dto.AdminPassword?.Trim() ?? "";

            if (storeName.Length == 0 || storeName.Length > 50)
                return BadRequest("Store name is required (up to 50 characters).");

            if (username.Length < 3 || username.Length > 30 || username.Contains(' '))
                return BadRequest("The Admin username must be 3 to 30 characters, with no spaces.");

            if (email.Length == 0 || !IsValidEmail(email))
                return BadRequest("Please enter a valid email for the Admin, so the password can be reset.");

            var passwordError = ValidatePassword(password);

            if (passwordError != null)
                return BadRequest(passwordError);

            var lowerName = storeName.ToLower();

            if (await _context.Stores.AnyAsync(s => s.Name.ToLower() == lowerName))
                return Conflict($"A store named \"{storeName}\" already exists.");

            if (await _context.Users.IgnoreQueryFilters().AnyAsync(u => u.Username.ToLower() == username.ToLower()))
                return Conflict("This username is already used by another account.");

            if (await _context.Users.IgnoreQueryFilters().AnyAsync(u => u.Email != null && u.Email.ToLower() == email.ToLower()))
                return Conflict("This email is already used by another account.");

            // The store and its Admin are saved together, or not at all
            await using var transaction = await _context.Database.BeginTransactionAsync();

            var store = new Store { Name = storeName, IsActive = true };
            _context.Stores.Add(store);
            await _context.SaveChangesAsync();

            var admin = new User
            {
                Username = username,
                Email = email,
                Password = BCrypt.Net.BCrypt.HashPassword(password),
                Role = "Admin",
                StoreId = store.Id,
                // The new owner chooses their own password at the first login
                MustChangePassword = true
            };

            _context.Users.Add(admin);
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return Ok(new { store.Id, store.Name, store.IsActive, AdminUsername = admin.Username });
        }

        // PUT: api/Store/5 - rename a store or switch it on or off
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateStore(int id, StoreUpdateDTO dto)
        {
            var store = await _context.Stores.FirstOrDefaultAsync(s => s.Id == id);

            if (store == null)
                return NotFound("Store not found.");

            var storeName = CleanText(dto.Name);

            if (storeName.Length == 0 || storeName.Length > 50)
                return BadRequest("Store name is required (up to 50 characters).");

            var lowerName = storeName.ToLower();

            if (await _context.Stores.AnyAsync(s => s.Id != id && s.Name.ToLower() == lowerName))
                return Conflict($"A store named \"{storeName}\" already exists.");

            store.Name = storeName;
            store.IsActive = dto.IsActive;
            await _context.SaveChangesAsync();

            return Ok(new { store.Id, store.Name, store.IsActive });
        }
    }
}
