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
    public class DebtController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public DebtController(ApplicationDbContext context)
        {
            _context = context;
        }

        // Real status, based on how much is still unpaid.
        private static string GetRealStatus(Debt debt)
        {
            if (debt.RemainingBalance <= 0) return "Paid";
            if (debt.RemainingBalance >= debt.Amount) return "Unpaid";
            return "Partial Paid";
        }

        [Authorize(Roles = "Admin,Staff")]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<DebtResponseDTO>>> GetDebts()
        {
            var debts = await _context.Debts
                .Include(d => d.Customer)
                .ToListAsync();

            var result = debts.Select(debt => new DebtResponseDTO
            {
                Id = debt.Id,
                CustomerId = debt.CustomerId,
                CustomerName = debt.Customer?.FullName ?? "",
                Amount = debt.Amount,
                DueDate = debt.DueDate.ToString("yyyy-MM-dd"),
                RemainingBalance = debt.RemainingBalance,
                Status = debt.Status,
                IsOverdue = debt.Status != "Paid" && debt.DueDate.Date < DateTime.Today,
                CreatedAt = debt.CreatedAt.ToString("yyyy-MM-dd")
            });

            return Ok(result);
        }

        [Authorize(Roles = "Admin,Staff")]
        [HttpGet("{id}")]
        public async Task<ActionResult<DebtResponseDTO>> GetDebt(int id)
        {
            var debt = await _context.Debts
                .Include(d => d.Customer)
                .FirstOrDefaultAsync(d => d.Id == id);

            if (debt == null)
            {
                return NotFound();
            }

            var result = new DebtResponseDTO
            {
                Id = debt.Id,
                CustomerId = debt.CustomerId,
                CustomerName = debt.Customer?.FullName ?? "",
                Amount = debt.Amount,
                DueDate = debt.DueDate.ToString("yyyy-MM-dd"),
                RemainingBalance = debt.RemainingBalance,
                Status = debt.Status,
                IsOverdue = debt.Status != "Paid" && debt.DueDate.Date < DateTime.Today,
                CreatedAt = debt.CreatedAt.ToString("yyyy-MM-dd")
            };

            return Ok(result);
        }

        [Authorize(Roles = "Admin,Staff")]
        [HttpPost]
        public async Task<ActionResult<Debt>> CreateDebt(DebtDTO dto)
        {
            var customer = await _context.Customers.FirstOrDefaultAsync(row => row.Id == dto.CustomerId);

            if (customer == null || customer.IsArchived)
            {
                return BadRequest("Customer not found.");
            }

            if (dto.Amount <= 0)
            {
                return BadRequest("Amount must be greater than zero.");
            }

            if (!DateTime.TryParse(dto.DueDate, out var dueDate))
            {
                return BadRequest("Invalid due date.");
            }

            var debt = new Debt
            {
                CustomerId = dto.CustomerId,
                Amount = dto.Amount,
                DueDate = dueDate,
                RemainingBalance = dto.Amount,
                Status = "Unpaid"
            };

            _context.Debts.Add(debt);
            await _context.SaveChangesAsync();

            var response = new DebtResponseDTO
            {
                Id = debt.Id,
                CustomerId = debt.CustomerId,
                CustomerName = customer.FullName,
                Amount = debt.Amount,
                DueDate = debt.DueDate.ToString("yyyy-MM-dd"),
                RemainingBalance = debt.RemainingBalance,
                Status = debt.Status,
                IsOverdue = debt.Status != "Paid" && debt.DueDate.Date < DateTime.Today,
                CreatedAt = debt.CreatedAt.ToString("yyyy-MM-dd")
            };

            return CreatedAtAction(nameof(GetDebt), new { id = debt.Id }, response);
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateDebt(int id, DebtDTO dto)
        {
            var debt = await _context.Debts.FirstOrDefaultAsync(row => row.Id == id);

            if (debt == null)
            {
                return NotFound();
            }

            var customer = await _context.Customers.FirstOrDefaultAsync(row => row.Id == dto.CustomerId);

            if (customer == null)
            {
                return BadRequest("Customer not found.");
            }

            if (dto.Amount <= 0)
            {
                return BadRequest("Amount must be greater than zero.");
            }

            if (!DateTime.TryParse(dto.DueDate, out var dueDate))
            {
                return BadRequest("Invalid due date.");
            }

            // Keep what the customer already paid
            var alreadyPaid = debt.Amount - debt.RemainingBalance;

            if (dto.Amount < alreadyPaid)
            {
                return BadRequest("Amount cannot be less than what the customer already paid.");
            }

            debt.CustomerId = dto.CustomerId;
            debt.Amount = dto.Amount;
            debt.RemainingBalance = dto.Amount - alreadyPaid;
            debt.DueDate = dueDate;
            debt.Status = GetRealStatus(debt);

            await _context.SaveChangesAsync();

            return NoContent();
        }

        [Authorize(Roles = "Admin,Staff")]
        [HttpPost("{id}/payment")]
        public async Task<IActionResult> PayDebt(int id, PaymentDTO dto)
        {
            var debt = await _context.Debts.FirstOrDefaultAsync(row => row.Id == id);

            if (debt == null)
            {
                return NotFound("Debt not found.");
            }

            if (dto.PaymentAmount <= 0)
            {
                return BadRequest("Payment amount must be greater than zero.");
            }

            if (dto.PaymentAmount > debt.RemainingBalance)
            {
                return BadRequest("Payment exceeds remaining balance.");
            }

            // Deduct payment
            debt.RemainingBalance -= dto.PaymentAmount;

            // Update status
            if (debt.RemainingBalance == 0)
            {
                debt.Status = "Paid";
            }
            else
            {
                debt.Status = "Partial Paid";
            }

            await _context.SaveChangesAsync();

            var customer = await _context.Customers.FirstOrDefaultAsync(row => row.Id == debt.CustomerId);

            // Fully paid and nothing else owed: move the customer to Archived.
            // They come back when they are added again.
            if (customer != null && !customer.IsArchived && debt.Status == "Paid")
            {
                var stillOwes = await _context.Debts.AnyAsync(d =>
                    d.CustomerId == customer.Id && d.Status != "Paid" && d.RemainingBalance > 0);

                if (!stillOwes)
                {
                    customer.IsArchived = true;
                    await _context.SaveChangesAsync();
                }
            }

            var response = new DebtResponseDTO
            {
                Id = debt.Id,
                CustomerId = debt.CustomerId,
                CustomerName = customer?.FullName ?? "",
                Amount = debt.Amount,
                DueDate = debt.DueDate.ToString("yyyy-MM-dd"),
                RemainingBalance = debt.RemainingBalance,
                Status = debt.Status,
                IsOverdue = debt.Status != "Paid" && debt.DueDate.Date < DateTime.Today,
                CreatedAt = debt.CreatedAt.ToString("yyyy-MM-dd")
            };

            return Ok(response);
        }

        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteDebt(int id)
        {
            var debt = await _context.Debts.FirstOrDefaultAsync(row => row.Id == id);

            if (debt == null)
            {
                return NotFound();
            }

            // A debt that is not fully paid (unpaid, partial or overdue)
            // can never be deleted. Deleting it would erase what the customer owes.
            if (debt.Status != "Paid" && debt.RemainingBalance > 0)
            {
                return Conflict(new
                {
                    message = $"This debt still has an unpaid balance of \u20b1{debt.RemainingBalance:N2}. " +
                              "It can only be deleted after it is fully paid."
                });
            }

            _context.Debts.Remove(debt);
            await _context.SaveChangesAsync();

            return NoContent();
        }

        [Authorize(Roles = "Admin,Staff")]
        [HttpGet("search")]
        public async Task<ActionResult<IEnumerable<DebtResponseDTO>>> SearchDebt(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return BadRequest("Status is required.");
            }

            var allDebts = await _context.Debts
                .Include(d => d.Customer)
                .ToListAsync();

            // "Overdue" is not saved as a status, so it is found by due date
            var debts = status.Trim().ToLower() == "overdue"
                ? allDebts.Where(d => d.Status != "Paid" && d.RemainingBalance > 0 &&
                                      d.DueDate.Date < DateTime.Today).ToList()
                : allDebts.Where(d => d.Status.ToLower() == status.Trim().ToLower()).ToList();

            var result = debts.Select(debt => new DebtResponseDTO
            {
                Id = debt.Id,
                CustomerId = debt.CustomerId,
                CustomerName = debt.Customer?.FullName ?? "",
                Amount = debt.Amount,
                DueDate = debt.DueDate.ToString("yyyy-MM-dd"),
                RemainingBalance = debt.RemainingBalance,
                Status = debt.Status,
                IsOverdue = debt.Status != "Paid" && debt.DueDate.Date < DateTime.Today,
                CreatedAt = debt.CreatedAt.ToString("yyyy-MM-dd")
            });

            return Ok(result);
        }

        [Authorize(Roles = "Admin,Staff")]
        [HttpGet("overdue")]
        public async Task<ActionResult<IEnumerable<DebtResponseDTO>>> GetOverdueDebts()
        {
            var overdueDebts = await _context.Debts
                .Include(d => d.Customer)
             .Where(d => d.DueDate.Date < DateTime.Today &&
            d.RemainingBalance > 0)
                .ToListAsync();

            var result = overdueDebts.Select(debt => new DebtResponseDTO
            {
                Id = debt.Id,
                CustomerId = debt.CustomerId,
                CustomerName = debt.Customer?.FullName ?? "",
                Amount = debt.Amount,
                DueDate = debt.DueDate.ToString("yyyy-MM-dd"),
                RemainingBalance = debt.RemainingBalance,
                Status = debt.Status,
                IsOverdue = true,
                CreatedAt = debt.CreatedAt.ToString("yyyy-MM-dd")
            });

            return Ok(result);
        }
    }
}