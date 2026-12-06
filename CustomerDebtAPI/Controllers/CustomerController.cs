using CustomerDebtAPI.Data;
using CustomerDebtAPI.DTOs;
using CustomerDebtAPI.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CustomerDebtAPI.Services;

namespace CustomerDebtAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class CustomerController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png" };
        private const long MaxFileSize = 5 * 1024 * 1024; // 5MB

        public CustomerController(ApplicationDbContext context)
        {
            _context = context;
        }

        // Tangtangon ang extra spaces: "Juan   Dela  Cruz " -> "Juan Dela Cruz"
        private static string CleanName(string name) =>
            Regex.Replace(name.Trim(), @"\s+", " ");

        // Username of the staff member who is logged in right now
        private string GetCurrentUsername() =>
            User.Identity?.Name
            ?? User.FindFirst(ClaimTypes.Name)?.Value
            ?? User.FindFirst("unique_name")?.Value
            ?? "Unknown";

        // The ID image must be a file that was uploaded through this system
        private bool IsOurUploadedImage(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;

            if (!uri.AbsolutePath.StartsWith("/Uploads/", StringComparison.OrdinalIgnoreCase))
                return false;

            var fileName = Path.GetFileName(uri.AbsolutePath);
            if (string.IsNullOrEmpty(fileName)) return false;

            var extension = Path.GetExtension(fileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(extension)) return false;

            var path = Path.Combine(Directory.GetCurrentDirectory(), "Uploads", fileName);
            return System.IO.File.Exists(path);
        }

        // Checks the ID number format, the image, and that the same ID is not
        // already used by another customer. Returns an error result, or null if all is fine.
        private async Task<ActionResult?> ValidateIdAsync(CustomerDTO dto, int? ignoreCustomerId, bool checkImageFile)
        {
            var formatError = IdRules.Validate(dto.IdType, dto.IdNumber);

            if (formatError != null)
                return BadRequest(new { message = formatError });

            if (checkImageFile && !IsOurUploadedImage(dto.IdImage))
                return BadRequest(new { message = "Please upload the ID image again. The attached image is not valid." });

            var normalized = IdRules.Normalize(dto.IdNumber);
            var idType = dto.IdType.Trim();
            var ignoreId = ignoreCustomerId ?? 0;

            var sameType = await _context.Customers
                .Where(c => c.Id != ignoreId && c.IdType == idType)
                .Select(c => new { c.FullName, c.IdNumber })
                .ToListAsync();

            var used = sameType.FirstOrDefault(c => IdRules.Normalize(c.IdNumber) == normalized);

            if (used != null)
            {
                return Conflict(new
                {
                    message = $"This {idType} number is already registered to {used.FullName}. " +
                              "One ID can only be used by one customer."
                });
            }

            return null;
        }

        // GET: api/customer
        [Authorize(Roles = "Admin,Staff")]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<Customer>>> GetCustomers()
        {
            return await _context.Customers
                .Where(c => !c.IsArchived)
                .ToListAsync();
        }

        // POST: api/customer
        [Authorize(Roles = "Admin,Staff")]
        [HttpPost]
        public async Task<ActionResult<Customer>> AddCustomer(CustomerDTO dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (string.IsNullOrWhiteSpace(dto.IdImage))
                return BadRequest(new { message = "Valid ID image is required." });

            var fullName = CleanName(dto.FullName);
            var lowered = fullName.ToLower();

            var sameName = await _context.Customers
                .FirstOrDefaultAsync(c => c.FullName.ToLower() == lowered);

            if (sameName != null && !sameName.IsArchived)
            {
                return Conflict(new { message = "Customer with this name already exists." });
            }

            var idProblem = await ValidateIdAsync(dto, sameName?.Id, checkImageFile: true);
            if (idProblem != null) return idProblem;

            if (!dto.IdVerified)
                return BadRequest(new { message = "Please confirm that you checked the ID and that it matches the details entered." });

            // Same name as an archived customer: bring them back with the new details
            // (their old debt and sales history stays with them).
            if (sameName != null)
            {
                sameName.Address = dto.Address.Trim();
                sameName.ContactNumber = dto.ContactNumber.Trim();
                sameName.IdType = dto.IdType;
                sameName.IdNumber = dto.IdNumber.Trim();
                sameName.IdImage = dto.IdImage;
                sameName.IdVerifiedBy = GetCurrentUsername();
                sameName.IdVerifiedAt = DateTime.Now;
                sameName.IsArchived = false;

                await _context.SaveChangesAsync();

                return Ok(sameName);
            }

            var customer = new Customer
            {
                FullName = fullName,
                Address = dto.Address.Trim(),
                ContactNumber = dto.ContactNumber.Trim(),
                IdType = dto.IdType,
                IdNumber = dto.IdNumber.Trim(),
                IdImage = dto.IdImage,
                CreatedAt = DateTime.Now,
                IdVerifiedBy = GetCurrentUsername(),
                IdVerifiedAt = DateTime.Now
            };

            _context.Customers.Add(customer);
            await _context.SaveChangesAsync();

            return Ok(customer);
        }

        // PUT: api/customer/1
        [Authorize(Roles = "Admin,Staff")]
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateCustomer(int id, CustomerDTO dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (string.IsNullOrWhiteSpace(dto.IdImage))
                return BadRequest(new { message = "Valid ID image is required." });

            var customer = await _context.Customers.FirstOrDefaultAsync(row => row.Id == id);

            if (customer == null)
                return NotFound();

            var fullName = CleanName(dto.FullName);
            var lowered = fullName.ToLower();

            // i-exclude ang kaugalingon nga customer
            var exists = await _context.Customers
                .AnyAsync(c => c.Id != id && c.FullName.ToLower() == lowered);

            if (exists)
                return Conflict(new { message = "Customer with this name already exists." });

            // The ID checks only run when the ID type, number or image was changed,
            // so older customers can still be edited (address, contact) as before.
            var imageChanged = dto.IdImage != customer.IdImage;

            var idChanged =
                !string.Equals(dto.IdType.Trim(), customer.IdType, StringComparison.OrdinalIgnoreCase) ||
                IdRules.Normalize(dto.IdNumber) != IdRules.Normalize(customer.IdNumber) ||
                imageChanged;

            if (idChanged)
            {
                var idProblem = await ValidateIdAsync(dto, id, checkImageFile: imageChanged);
                if (idProblem != null) return idProblem;

                if (!dto.IdVerified)
                    return BadRequest(new { message = "Please confirm that you checked the ID and that it matches the details entered." });

                customer.IdVerifiedBy = GetCurrentUsername();
                customer.IdVerifiedAt = DateTime.Now;
            }

            customer.FullName = fullName;
            customer.Address = dto.Address.Trim();
            customer.ContactNumber = dto.ContactNumber.Trim();
            customer.IdType = dto.IdType;
            customer.IdNumber = dto.IdNumber.Trim();
            customer.IdImage = dto.IdImage;

            await _context.SaveChangesAsync();

            return Ok(customer);
        }

        // DELETE: api/customer/1
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteCustomer(int id)
        {
            var customer = await _context.Customers.FirstOrDefaultAsync(row => row.Id == id);

            if (customer == null)
                return NotFound();

            var unpaidBalance = await _context.Debts
                .Where(d => d.CustomerId == id && d.Status != "Paid")
                .SumAsync(d => (decimal?)d.RemainingBalance) ?? 0;

            if (unpaidBalance > 0)
            {
                return Conflict(new
                {
                    message = $"{customer.FullName} still has an unpaid balance of \u20b1{unpaidBalance:N2}. " +
                              "Please settle the debt first before deleting this customer."
                });
            }

            var hasDebts = await _context.Debts.AnyAsync(d => d.CustomerId == id);
            var hasSales = await _context.Sales.AnyAsync(s => s.CustomerId == id);

            // Nothing owed, but there is history: archive the customer.
            // They disappear from the lists and the history stays in the reports.
            if (hasDebts || hasSales)
            {
                customer.IsArchived = true;
                await _context.SaveChangesAsync();

                return Ok(new
                {
                    archived = true,
                    message = $"{customer.FullName} was archived. Past debts and sales are kept in the records."
                });
            }

            // A customer with no history at all can be deleted for good
            _context.Customers.Remove(customer);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                archived = false,
                message = $"{customer.FullName} was deleted."
            });
        }

        // DELETE: api/customer/archived/1  (Admin only, permanent)
        [Authorize(Roles = "Admin")]
        [HttpDelete("archived/{id}")]
        public async Task<IActionResult> DeleteArchivedCustomer(int id)
        {
            var customer = await _context.Customers.FirstOrDefaultAsync(c => c.Id == id && c.IsArchived);

            if (customer == null)
                return NotFound(new { message = "Archived customer not found." });

            await PermanentlyRemoveAsync(new List<int> { id });

            return Ok(new { deleted = 1, message = $"{customer.FullName} was permanently deleted." });
        }

        // DELETE: api/customer/archived  (Admin only, permanent, every archived customer)
        [Authorize(Roles = "Admin")]
        [HttpDelete("archived")]
        public async Task<IActionResult> DeleteAllArchivedCustomers()
        {
            var ids = await _context.Customers
                .Where(c => c.IsArchived)
                .Select(c => c.Id)
                .ToListAsync();

            if (ids.Count == 0)
                return Ok(new { deleted = 0, message = "There are no archived customers." });

            await PermanentlyRemoveAsync(ids);

            return Ok(new { deleted = ids.Count, message = $"{ids.Count} archived customer(s) were permanently deleted." });
        }

        // Removes the customers together with their debts, debt items, sales and sale items.
        private async Task PermanentlyRemoveAsync(List<int> customerIds)
        {
            using var tx = await _context.Database.BeginTransactionAsync();

            var debts = await _context.Debts
                .Include(d => d.DebtItems)
                .Where(d => customerIds.Contains(d.CustomerId))
                .ToListAsync();

            foreach (var d in debts)
                _context.DebtItems.RemoveRange(d.DebtItems);
            _context.Debts.RemoveRange(debts);

            var sales = await _context.Sales
                .Include(s => s.SaleItems)
                .Where(s => s.CustomerId != null && customerIds.Contains(s.CustomerId.Value))
                .ToListAsync();

            foreach (var s in sales)
                _context.SaleItems.RemoveRange(s.SaleItems);
            _context.Sales.RemoveRange(sales);

            var customers = await _context.Customers
                .Where(c => customerIds.Contains(c.Id))
                .ToListAsync();
            _context.Customers.RemoveRange(customers);

            await _context.SaveChangesAsync();
            await tx.CommitAsync();
        }

        // GET: api/customer/archived
        [Authorize(Roles = "Admin,Staff")]
        [HttpGet("archived")]
        public async Task<ActionResult<IEnumerable<Customer>>> GetArchivedCustomers()
        {
            return await _context.Customers
                .Where(c => c.IsArchived)
                .OrderBy(c => c.FullName)
                .ToListAsync();
        }

        // POST: api/customer/1/restore
        [Authorize(Roles = "Admin")]
        [HttpPost("{id}/restore")]
        public async Task<IActionResult> RestoreCustomer(int id)
        {
            var customer = await _context.Customers.FirstOrDefaultAsync(row => row.Id == id);

            if (customer == null)
                return NotFound(new { message = "Customer not found." });

            if (!customer.IsArchived)
                return Ok(new { message = "This customer is already active." });

            var nameTaken = await _context.Customers.AnyAsync(c =>
                !c.IsArchived && c.Id != id && c.FullName.ToLower() == customer.FullName.ToLower());

            if (nameTaken)
                return Conflict(new { message = "An active customer with the same name already exists, so this one cannot be restored." });

            customer.IsArchived = false;
            await _context.SaveChangesAsync();

            return Ok(new { message = $"{customer.FullName} was restored." });
        }

        // GET: api/customer/1
        [Authorize(Roles = "Admin,Staff")]
        [HttpGet("{id}")]
        public async Task<ActionResult<Customer>> GetCustomer(int id)
        {
            var customer = await _context.Customers.FirstOrDefaultAsync(row => row.Id == id);

            if (customer == null)
                return NotFound();

            return customer;
        }

        [Authorize(Roles = "Admin,Staff")]
        [HttpGet("{id}/debts")]
        public async Task<ActionResult<IEnumerable<Debt>>> GetCustomerDebts(int id)
        {
            var customer = await _context.Customers.FirstOrDefaultAsync(row => row.Id == id);

            if (customer == null)
                return NotFound("Customer not found.");

            var debts = await _context.Debts
                .Where(d => d.CustomerId == id)
                .ToListAsync();

            return Ok(debts);
        }

        [Authorize(Roles = "Admin,Staff")]
        [HttpGet("search")]
        public async Task<ActionResult<IEnumerable<Customer>>> SearchCustomer(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return Ok(await _context.Customers
                    .Where(c => !c.IsArchived)
                    .ToListAsync());

            var customers = await _context.Customers
                .Where(c => !c.IsArchived && c.FullName.Contains(name))
                .ToListAsync();

            return Ok(customers);
        }

        [Authorize(Roles = "Admin,Staff")]
        [HttpPost("upload-id")]
        public async Task<IActionResult> UploadCustomerId([FromForm] UploadIdDTO dto)
        {
            if (dto.File == null || dto.File.Length == 0)
                return BadRequest("No file uploaded.");

            if (dto.File.Length > MaxFileSize)
                return BadRequest("File is too large. Max size is 5MB.");

            var extension = Path.GetExtension(dto.File.FileName).ToLowerInvariant();

            if (!AllowedExtensions.Contains(extension))
                return BadRequest("Only JPG, JPEG, or PNG files are allowed.");

            // Too small to be a readable photo of an ID
            if (dto.File.Length < 10 * 1024)
                return BadRequest("The image is too small or unclear. Please take a clearer photo of the ID.");

            // The file must really be a JPG or PNG, not just named like one
            var header = new byte[8];
            int bytesRead;

            using (var headerStream = dto.File.OpenReadStream())
            {
                bytesRead = await headerStream.ReadAsync(header, 0, header.Length);
            }

            var isJpeg = bytesRead >= 3 &&
                         header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;

            var isPng = bytesRead >= 8 &&
                        header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                        header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A;

            if ((extension == ".png" && !isPng) ||
                ((extension == ".jpg" || extension == ".jpeg") && !isJpeg))
            {
                return BadRequest("The file is not a real JPG or PNG image.");
            }

            var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "Uploads");

            if (!Directory.Exists(uploadsFolder))
                Directory.CreateDirectory(uploadsFolder);

            var fileName = Guid.NewGuid() + extension;
            var filePath = Path.Combine(uploadsFolder, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await dto.File.CopyToAsync(stream);
            }

            var imageUrl = $"{Request.Scheme}://{Request.Host}/Uploads/{fileName}";

            return Ok(new { imageUrl });
        }
    }
}