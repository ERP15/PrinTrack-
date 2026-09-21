using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Data;
using PrintTrack.Models;
using System.Security.Claims;
using System.Linq;
using Microsoft.EntityFrameworkCore;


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
        public IActionResult SaveSale([FromBody] SaleRequest request)
        {
            using var transaction = _context.Database.BeginTransaction();
            try
            {
                var grandTotal = request?.GrandTotal ?? 0m;
                var cartItems = request?.CartItems ?? new List<SalesDetails>();
                var paymentMethod = request?.PaymentMethod ?? "Cash";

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

                // Validate stock only for retail items (not services)
                foreach (var item in cartItems)
                {
                    // Skip validation for service items (ItemID is null)
                    if (item.ItemID.HasValue)
                    {
                        var inventoryItem = _context.Inventory.FirstOrDefault(i => i.ItemID == item.ItemID);
                        if (inventoryItem == null)
                        {
                            return Json(new { success = false, message = $"Item with ID {item.ItemID} not found" });
                        }

                        if (item.Quantity > inventoryItem.Quantity)
                        {
                            return Json(new { success = false, message = $"Not enough stock for item {inventoryItem.ItemName}" });
                        }
                    }
                }

                // Create new sale
                var sale = new Sales()
                {
                    TransactionDate = DateTime.Now,
                    TotalAmount = grandTotal,
                    ProcessedBy = userId,
                    PaymentMethod = paymentMethod,
                    PaymentStatus = paymentMethod == "Credit" ? "Unpaid" : "Paid"
                };

                // If credit sale, add client name and due date
                if (paymentMethod == "Credit")
                {
                    if (string.IsNullOrWhiteSpace(request?.ClientName))
                    {
                        return Json(new { success = false, message = "Client name is required for credit sales" });
                    }

                    if (request.DueDate == null || request.DueDate <= DateTime.Now)
                    {
                        return Json(new { success = false, message = "Due date must be in the future" });
                    }

                    sale.ClientName = request.ClientName;  // Changed from CustomerName to ClientName
                    sale.DueDate = request.DueDate;
                }

                _context.Sales.Add(sale);
                _context.SaveChanges();

                // Save sale details and update inventory
                foreach (var item in cartItems)
                {
                    item.SaleID = sale.SaleID;
                    item.SubTotal = item.Quantity * item.UnitPrice;

                    _context.SalesDetails.Add(item);

                    // Only update inventory for retail items (when ItemID is not null)
                    if (item.ItemID.HasValue)
                    {
                        var inventoryItem = _context.Inventory.FirstOrDefault(i => i.ItemID == item.ItemID);
                        if (inventoryItem != null)
                        {
                            inventoryItem.Quantity -= item.Quantity;
                            inventoryItem.Status ??= "Active";

                            if (inventoryItem.Quantity <= inventoryItem.ReorderLevel)
                            {
                                inventoryItem.Status = "Low Stock";
                            }
                        }
                    }
                }

                _context.SaveChanges();
                transaction.Commit();

                return Json(new { success = true, message = "Transaction saved successfully", saleId = sale.SaleID });
            }
            catch (Exception ex)
            {
                transaction.Rollback();
                var inner = ex.InnerException?.Message ?? ex.Message;
                return Json(new { success = false, message = $"Error: {inner}" });
            }
        }

        [HttpGet]
        public JsonResult GetAllItems()
        {
            try
            {
                var items = _context.Inventory
                    .Where(i => i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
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
                var normalized = term.Trim();

                var items = _context.Inventory
                    .Where(i =>
                        // match the term in the name (database-side LIKE)
                        EF.Functions.Like(i.ItemName, $"%{normalized}%")
                        // treat null as active and include Low Stock as searchable
                        && (i.Status == null || i.Status == "Active" || i.Status == "Low Stock")
                    )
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

        // NEW: Get paper items for printing
        [HttpGet]
        public JsonResult GetPaperItems()
        {
            try
            {
                var bondPaperCategory = _context.Categories.FirstOrDefault(c => c.CategoryName == "Bond Paper");

                if (bondPaperCategory == null)
                {
                    return Json(new { error = "Bond Paper category not found" });
                }

                var paperItems = _context.Inventory
                .Where(i => i.CategoryID == bondPaperCategory.CategoryID
                    && (i.Status == null || i.Status == "Active" || i.Status == "Low Stock"))
                .Select(i => new
               {
                   itemId = i.ItemID,
                   itemName = i.ItemName,
                   unitPrice = i.UnitPrice,
                   quantity = i.Quantity
               }).ToList();

                return Json(paperItems);
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }
    }
}