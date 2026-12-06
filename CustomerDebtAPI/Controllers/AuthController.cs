using CustomerDebtAPI.Data;
using CustomerDebtAPI.DTOs;
using CustomerDebtAPI.Models;
using CustomerDebtAPI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using BCrypt.Net;

namespace CustomerDebtAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IEmailService _emailService;
        private readonly IWebHostEnvironment _environment;

        // The reset link stops working after this many minutes
        private const int ResetLinkMinutes = 30;

        public AuthController(
            ApplicationDbContext context,
            IConfiguration configuration,
            IEmailService emailService,
            IWebHostEnvironment environment)
        {
            _context = context;
            _configuration = configuration;
            _emailService = emailService;
            _environment = environment;
        }

        private static string HashToken(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        // Same password rules as creating a user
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

        // Step 1: the user asks for a reset link
        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordDTO dto)
        {
            // Same answer whether the account exists or not,
            // so nobody can find out which usernames are real.
            var genericResponse = new
            {
                message = "If an account with that username or email exists, " +
                          "a password reset link has been sent to its email. " +
                          "If nothing arrives, ask your admin to check that your email is saved."
            };

            var input = dto.Identifier?.Trim();

            if (string.IsNullOrWhiteSpace(input))
            {
                return BadRequest("Please enter your username or email.");
            }

            var lower = input.ToLower();

            var user = await _context.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u =>
                u.Username.ToLower() == lower ||
                (u.Email != null && u.Email.ToLower() == lower));

            if (user == null || string.IsNullOrWhiteSpace(user.Email))
            {
                return Ok(genericResponse);
            }

            // A link was sent less than 1 minute ago: do not send another one
            if (user.PasswordResetExpiry.HasValue &&
                user.PasswordResetExpiry.Value > DateTime.UtcNow.AddMinutes(ResetLinkMinutes - 1))
            {
                return Ok(genericResponse);
            }

            // Random code. The email gets the code, the database gets only its hash.
            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');

            user.PasswordResetTokenHash = HashToken(token);
            user.PasswordResetExpiry = DateTime.UtcNow.AddMinutes(ResetLinkMinutes);
            await _context.SaveChangesAsync();

            var frontendUrl = _configuration["Email:FrontendUrl"]
                ?? (_environment.IsDevelopment()
                    ? "http://localhost:5173"
                    : "https://customer-debt-frontend.vercel.app");

            var link = $"{frontendUrl.TrimEnd('/')}/reset-password?token={token}";

            var sent = await _emailService.SendPasswordResetAsync(user.Email, user.Username, link);

            if (!sent)
            {
                // The email did not go out, so the link must not stay valid
                user.PasswordResetTokenHash = null;
                user.PasswordResetExpiry = null;
                await _context.SaveChangesAsync();
            }

            return Ok(genericResponse);
        }

        // Checks the link before the user types a new password
        [HttpGet("reset-password/validate")]
        public async Task<IActionResult> ValidateResetToken([FromQuery] string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return BadRequest("This reset link is invalid or has expired.");
            }

            var hash = HashToken(token.Trim());

            var valid = await _context.Users.IgnoreQueryFilters().AnyAsync(u =>
                u.PasswordResetTokenHash == hash &&
                u.PasswordResetExpiry > DateTime.UtcNow);

            if (!valid)
            {
                return BadRequest("This reset link is invalid or has expired.");
            }

            return Ok();
        }

        // Step 2: the user sets a new password with the link
        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword(ResetPasswordDTO dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Token) ||
                string.IsNullOrWhiteSpace(dto.NewPassword))
            {
                return BadRequest("The reset link and the new password are required.");
            }

            var newPassword = dto.NewPassword.Trim();

            var passwordError = ValidatePassword(newPassword);

            if (passwordError != null)
            {
                return BadRequest(passwordError);
            }

            var hash = HashToken(dto.Token.Trim());

            var user = await _context.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u =>
                u.PasswordResetTokenHash == hash &&
                u.PasswordResetExpiry > DateTime.UtcNow);

            if (user == null)
            {
                return BadRequest("This reset link is invalid or has expired. Please request a new one.");
            }

            user.Password = BCrypt.Net.BCrypt.HashPassword(newPassword);
            user.MustChangePassword = false;

            // The link can be used only once
            user.PasswordResetTokenHash = null;
            user.PasswordResetExpiry = null;

            await _context.SaveChangesAsync();

            return Ok(new { message = "Your password was changed. You can now sign in." });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login(LoginDTO login)
        {
            if (string.IsNullOrWhiteSpace(login.Username) || string.IsNullOrWhiteSpace(login.Password))
            {
                return BadRequest("Username and password are required.");
            }

            var inputUsername = login.Username.Trim();

            // Query directly from database
            var user = await _context.Users
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Username.ToLower() == inputUsername.ToLower());

            if (user == null)
            {
                return Unauthorized("Invalid username or password.");
            }

            // Verify hashed password
            bool isPasswordValid = BCrypt.Net.BCrypt.Verify(login.Password, user.Password);

            if (!isPasswordValid)
            {
                return Unauthorized("Invalid username or password.");
            }

            // A store that the app owner switched off cannot log in
            var storeName = await GetActiveStoreNameAsync(user);

            if (user.StoreId != null && storeName == null)
            {
                return Unauthorized("This store account is switched off. Please contact the app owner.");
            }

            return Ok(new
            {
                token = BuildToken(user),
                username = user.Username,
                role = user.Role,
                storeName,
                mustChangePassword = user.MustChangePassword
            });
        }

        // Name of the user's store when it is active. Null for the Superadmin (no store)
        // and for a store that is switched off.
        private async Task<string?> GetActiveStoreNameAsync(User user)
        {
            if (user.StoreId == null) return null;

            return await _context.Stores
                .Where(st => st.Id == user.StoreId && st.IsActive)
                .Select(st => st.Name)
                .FirstOrDefaultAsync();
        }

        // Builds the login token. While the password must be changed,
        // the token carries a marker so the API blocks everything else.
        private string BuildToken(User user)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Role, user.Role ?? "Staff")
            };

            // The store decides which data this user can see
            if (user.StoreId != null)
                claims.Add(new Claim("store_id", user.StoreId.Value.ToString()));

            if (user.MustChangePassword)
                claims.Add(new Claim("must_change_password", "true"));

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]));

            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _configuration["Jwt:Issuer"],
                audience: _configuration["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddHours(2),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        // The logged-in user chooses their own password (also used for the forced first change)
        [HttpPost("change-password")]
        [Microsoft.AspNetCore.Authorization.Authorize]
        public async Task<IActionResult> ChangePassword(ChangePasswordDTO dto)
        {
            if (string.IsNullOrWhiteSpace(dto.CurrentPassword) ||
                string.IsNullOrWhiteSpace(dto.NewPassword))
            {
                return BadRequest("Please enter your current password and a new password.");
            }

            var idText = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(idText, out var userId))
                return Unauthorized();

            var user = await _context.Users.IgnoreQueryFilters().FirstOrDefaultAsync(row => row.Id == userId);

            if (user == null)
                return Unauthorized();

            if (!BCrypt.Net.BCrypt.Verify(dto.CurrentPassword, user.Password))
                return BadRequest("The current password is not correct.");

            var newPassword = dto.NewPassword.Trim();

            var passwordError = ValidatePassword(newPassword);

            if (passwordError != null)
                return BadRequest(passwordError);

            if (newPassword == dto.CurrentPassword.Trim())
                return BadRequest("The new password must be different from the temporary one.");

            user.Password = BCrypt.Net.BCrypt.HashPassword(newPassword);
            user.MustChangePassword = false;
            user.PasswordResetTokenHash = null;
            user.PasswordResetExpiry = null;

            await _context.SaveChangesAsync();

            // New token without the "must change" marker
            return Ok(new
            {
                message = "Your password was changed.",
                token = BuildToken(user),
                username = user.Username,
                role = user.Role,
                storeName = await GetActiveStoreNameAsync(user),
                mustChangePassword = false
            });
        }
    }
}