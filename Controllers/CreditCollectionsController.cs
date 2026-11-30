using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Models;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin,Owner")]
    public class CreditCollectionsController : Controller
    {
        private readonly ApplicationDBContext _context;

        public CreditCollectionsController(ApplicationDBContext context)
        {
            _context = context;
        }

        private bool IsAdminOrOwner()
        {
            return User.IsInRole("Admin") || User.IsInRole("Owner");
        }

        private bool TryGetCurrentUserId(out int userId)
        {
            var userIdClaim = User.FindFirst("UserId")?.Value;
            return int.TryParse(userIdClaim, out userId);
        }

        public static decimal CalculateOutstandingBalance(
            Sales sale,
            decimal totalPaid,
            decimal totalAdjustments,
            bool isVoided,
            bool hasLedger)
        {
            if (isVoided)
            {
                return 0m;
            }

            if (!hasLedger && string.Equals(sale.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
            {
                return 0m;
            }

            var remaining = Math.Round(sale.TotalAmount - totalPaid + totalAdjustments, 2, MidpointRounding.AwayFromZero);
            return remaining < 0m ? 0m : remaining;
        }

        public async Task<IActionResult> Index(string tab = "unpaid")
        {
            var currentUserId = 0;
            if (!IsAdminOrOwner() && !TryGetCurrentUserId(out currentUserId))
            {
                return Forbid();
            }

            var query = _context.Sales
                .Include(s => s.Reversal)
                .Include(s => s.CreditPayments)
                .Include(s => s.CreditAdjustments)
                .Where(s => s.PaymentMethod == "Credit" && s.Reversal == null);

            if (!IsAdminOrOwner())
            {
                query = query.Where(s => s.ProcessedBy == currentUserId);
            }

            var salesList = await query
                .OrderBy(s => s.DueDate)
                .ToListAsync();

            var today = DateTime.Now.Date;
            var creditSales = salesList
                .Select(s =>
                {
                    var hasLedger = s.CreditPayments.Count > 0 || s.CreditAdjustments.Count > 0;
                    var paid = s.CreditPayments.Sum(p => p.Amount);
                    var adjustments = s.CreditAdjustments.Sum(a => a.AdjustmentAmount);
                    var outstanding = CalculateOutstandingBalance(s, paid, adjustments, s.Reversal != null, hasLedger);

                    return new CreditSaleDto
                    {
                        SaleID = s.SaleID,
                        ClientName = s.ClientName,
                        TotalAmount = s.TotalAmount,
                        DueDate = s.DueDate,
                        PaymentStatus = s.PaymentStatus,
                        TransactionDate = s.TransactionDate,
                        DaysOverdue = outstanding > 0m && s.DueDate.HasValue && s.DueDate.Value.Date < today
                            ? (int)(today - s.DueDate.Value.Date).TotalDays
                            : (int?)null,
                        DaysUntilDue = outstanding > 0m && s.DueDate.HasValue && s.DueDate.Value.Date > today
                            ? (int)(s.DueDate.Value.Date - today).TotalDays
                            : (int?)null
                    };
                })
                .ToList();

            ViewBag.ActiveTab = tab;
            return View("~/Views/Admin/CreditCollections.cshtml", creditSales);
        }
    }
}
