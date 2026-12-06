using CustomerDebtAPI.Data;
using CustomerDebtAPI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BCrypt.Net;
using System.Net.Mail;
using System.Security.Claims;

namespace CustomerDebtAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class UserController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public UserController(ApplicationDbContext context)
        {
            _context = context;
        }

        private const string AdminRole = "Admin";
        private const string StaffRole = "Staff";

        // Only "Admin" and "Staff" are real roles. Returns null for anything else.
        private static string? NormalizeRole(string? role)
        {
            if (string.IsNullOrWhiteSpace(role)) return StaffRole;

            var r = role.Trim();

            if (r.Equals(AdminRole, StringComparison.OrdinalIgnoreCase)) return AdminRole;
            if (r.Equals(StaffRole, StringComparison.OrdinalIgnoreCase)) return StaffRole;

            return null;
        }

        private static bool IsAdmin(User user) =>
            user.Role.Equals(AdminRole, StringComparison.OrdinalIgnoreCase);

        // Id of the account that is logged in right now (from the login token)
        private int? GetCurrentUserId()
        {
            var value = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                        ?? User.FindFirst("nameid")?.Value
                        ?? User.FindFirst("sub")?.Value;

            return int.TryParse(value, out var id) ? id : null;
        }

        // Checks that the text looks like a real email address
        private static bool IsValidEmail(string email)
        {
            try
            {
                var address = new MailAddress(email);
                return address.Address == email && email.Contains('.');
            }
            catch
            {
                return false;
            }
        }

        // GET: api/User
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAllUsers()
        {
            var users = await _context.Users
                .Select(u => new
                {
                    u.Id,
                    u.Username,
                    u.Role,
                    u.Email
                })
                .ToListAsync();

            return Ok(users);
        }

        // GET: api/User/5
        [HttpGet("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetUserById(int id)
        {
            var user = await _context.Users.FirstOrDefaultAsync(row => row.Id == id);

            if (user == null)
                return NotFound("User not found.");

            return Ok(new { user.Id, user.Username, user.Role, user.Email });
        }

        // POST: api/User
        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateUser(User newUser)
        {
            if (string.IsNullOrWhiteSpace(newUser.Username) ||
                string.IsNullOrWhiteSpace(newUser.Password))
            {
                return BadRequest("Username and password are required.");
            }

            // There is only one Admin (the store owner). New accounts are Staff.
            var newRole = NormalizeRole(newUser.Role);

            if (newRole == null)
                return BadRequest("Role must be Admin or Staff.");

            if (newRole == AdminRole)
                return BadRequest("There is only one Admin account (the store owner). New accounts must be Staff.");

            // ===== Password Strength Validation =====
            if (newUser.Password.Length < 8)
                return BadRequest("Password must be at least 8 characters long.");

            if (!newUser.Password.Any(char.IsUpper))
                return BadRequest("Password must contain at least one uppercase letter.");

            if (!newUser.Password.Any(char.IsLower))
                return BadRequest("Password must contain at least one lowercase letter.");

            if (!newUser.Password.Any(char.IsDigit))
                return BadRequest("Password must contain at least one number.");

            if (!newUser.Password.Any(ch => !char.IsLetterOrDigit(ch)))
                return BadRequest("Password must contain at least one special character (!@#$%^&*).");
            // ========================================

            // Usernames are unique across all stores, because the login has no store field
            var exists = await _context.Users
                .IgnoreQueryFilters()
                .AnyAsync(u => u.Username.ToLower() == newUser.Username.Trim().ToLower());

            if (exists)
            {
                return BadRequest("Username already exists.");
            }

            var email = newUser.Email?.Trim();

            if (!string.IsNullOrEmpty(email))
            {
                if (!IsValidEmail(email))
                    return BadRequest("Please enter a valid email address.");

                var emailTaken = await _context.Users
                    .IgnoreQueryFilters()
                    .AnyAsync(u => u.Email != null && u.Email.ToLower() == email.ToLower());

                if (emailTaken)
                    return BadRequest("This email is already used by another account.");
            }

            var user = new User
            {
                Username = newUser.Username.Trim(),
                Email = string.IsNullOrEmpty(email) ? null : email,
                Password = BCrypt.Net.BCrypt.HashPassword(newUser.Password.Trim()),
                Role = newRole,
                // The new user works for the same store as the Admin who created the account
                StoreId = int.TryParse(User.FindFirstValue("store_id"), out var storeId) ? storeId : null,
                // The Staff must choose their own password at the first login
                MustChangePassword = true
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "User created successfully.",
                id = user.Id,
                username = user.Username,
                role = user.Role
            });
        }

        // PUT: api/User/5
        [HttpPut("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateUser(int id, User updatedUser)
        {
            var user = await _context.Users.FirstOrDefaultAsync(row => row.Id == id);

            if (user == null)
                return NotFound("User not found.");

            // ===== Role rules: there is only one Admin (the store owner) =====
            var newRole = updatedUser.Role == null ? user.Role : NormalizeRole(updatedUser.Role);

            if (newRole == null)
                return BadRequest("Role must be Admin or Staff.");

            var adminCount = await _context.Users.CountAsync(u => u.Role == AdminRole);
            var isAdminNow = IsAdmin(user);

            if (newRole == AdminRole && !isAdminNow && adminCount >= 1)
                return BadRequest("There is only one Admin account (the store owner). Other accounts must stay Staff.");

            if (newRole != AdminRole && isAdminNow && adminCount <= 1)
                return BadRequest("The Admin account cannot be changed to Staff. There must always be one Admin.");
            // ==================================================================

            // A new username must be unused in every store, because the login has no store field
            var wantedUsername = updatedUser.Username?.Trim();

            if (!string.IsNullOrEmpty(wantedUsername) &&
                !wantedUsername.Equals(user.Username, StringComparison.OrdinalIgnoreCase))
            {
                var usernameTaken = await _context.Users
                    .IgnoreQueryFilters()
                    .AnyAsync(u => u.Id != id && u.Username.ToLower() == wantedUsername.ToLower());

                if (usernameTaken)
                    return BadRequest("Username already exists.");
            }

            user.Username = updatedUser.Username?.Trim() ?? user.Username;
            user.Role = newRole;

            // Email: null = keep as is, empty = remove, text = change
            if (updatedUser.Email != null)
            {
                var email = updatedUser.Email.Trim();

                if (email.Length == 0)
                {
                    user.Email = null;
                }
                else
                {
                    if (!IsValidEmail(email))
                        return BadRequest("Please enter a valid email address.");

                    var emailTaken = await _context.Users.IgnoreQueryFilters().AnyAsync(u =>
                        u.Id != id && u.Email != null && u.Email.ToLower() == email.ToLower());

                    if (emailTaken)
                        return BadRequest("This email is already used by another account.");

                    user.Email = email;
                }
            }

            // The Admin must have an email, or nobody can reset the password
            if (newRole == AdminRole && string.IsNullOrWhiteSpace(user.Email))
                return BadRequest("The Admin account needs an email so its password can be reset.");

            // Only update password if a new one is provided
            if (!string.IsNullOrWhiteSpace(updatedUser.Password))
            {
                // ===== Password Strength Validation =====
                if (updatedUser.Password.Length < 8)
                    return BadRequest("Password must be at least 8 characters long.");

                if (!updatedUser.Password.Any(char.IsUpper))
                    return BadRequest("Password must contain at least one uppercase letter.");

                if (!updatedUser.Password.Any(char.IsLower))
                    return BadRequest("Password must contain at least one lowercase letter.");

                if (!updatedUser.Password.Any(char.IsDigit))
                    return BadRequest("Password must contain at least one number.");

                if (!updatedUser.Password.Any(ch => !char.IsLetterOrDigit(ch)))
                    return BadRequest("Password must contain at least one special character (!@#$%^&*).");
                // ========================================

                user.Password = BCrypt.Net.BCrypt.HashPassword(updatedUser.Password.Trim());

                // A password set by the Admin for a Staff is temporary.
                // The Admin's own password is never forced to change.
                user.MustChangePassword = !IsAdmin(user);
            }

            await _context.SaveChangesAsync();

            return Ok(new { message = "User updated successfully." });
        }

        // DELETE: api/User/5
        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(int id)
        {
            var user = await _context.Users.FirstOrDefaultAsync(row => row.Id == id);

            if (user == null)
                return NotFound("User not found.");

            // The last Admin can never be deleted
            if (IsAdmin(user))
            {
                var adminCount = await _context.Users.CountAsync(u => u.Role == AdminRole);

                if (adminCount <= 1)
                    return BadRequest("The Admin account cannot be deleted. There must always be one Admin.");
            }

            // Nobody can delete the account they are logged in with
            if (GetCurrentUserId() == user.Id)
                return BadRequest("You cannot delete the account you are logged in with.");

            _context.Users.Remove(user);
            await _context.SaveChangesAsync();

            return Ok(new { message = "User deleted successfully." });
        }
    }
}