using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Data;
using PrintTrack.Models;
using System.Security.Claims;
using System.Linq;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Staff")]
    public class SalesController : Controller
    {
        private readonly ApplicationDBContext _context;

        public SalesController(ApplicationDBContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var items = _context.Inventory.ToList();
            return View(items);
        }

        public IActionResult Sales()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SaveSale(decimal grandTotal)
        {
            try
            {
                // Validate grand total
                if (grandTotal <= 0)
                {
                    return Json(new { success = false, message = "Grand total must be greater than 0" });
                }

                // Get current user ID from claims
                var userIdClaim = User.FindFirst("UserId");
                if (userIdClaim == null || !int.TryParse(userIdClaim.Value, out int userId))
                {
                    return Json(new { success = false, message = "User information not found" });
                }

                // Create new sale
                var sale = new Sales()
                {
                    TransactionDate = DateTime.Now,
                    TotalAmount = grandTotal,
                    ProcessedBy = userId,
                    PaymentMethod = "Cash",
                    Remarks = string.Empty
                };

                _context.Sales.Add(sale);
                _context.SaveChanges();

                return Json(new { success = true, message = "Transaction saved successfully", saleId = sale.SaleID });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = $"Error: {ex.Message}" });
            }
        }

        [HttpGet]
        public JsonResult GetAllItems()
        {
            try
            {
                var items = _context.Inventory
                    .Where(i => i.Status == "Active")
                    .Select(i => new
                    {
                        i.ItemID,
                        i.ItemName,
                        i.UnitPrice,
                        i.Quantity
                    }).ToList();

                return Json(items);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        [HttpGet]
        public JsonResult SearchItem(string term)
        {
            if (string.IsNullOrWhiteSpace(term))
            {
                return Json(new List<object>());
            }

            try
            {
                var items = _context.Inventory
                    .Where(i => i.ItemName.Contains(term) && i.Status == "Active")
                    .Select(i => new
                    {
                        i.ItemID,
                        i.ItemName,
                        i.UnitPrice,
                        i.Quantity
                    }).ToList();

                return Json(items);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }
    }
}