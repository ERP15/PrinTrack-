using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Data;
using PrintTrack.Models;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly ApplicationDBContext _context;

        public AdminController(ApplicationDBContext context)
        {
            _context = context;
        }

        public IActionResult Dashboard()
        {
            var allInventory = _context.Inventory.ToList();

            var dashboardData = new
            {
                TotalInventoryValue = allInventory.Sum(i => i.Quantity * i.UnitPrice),
                TotalItems = allInventory.Sum(i => i.Quantity),
                LowStockItems = allInventory.Count(i => (i.Status ?? "Active") == "Low Stock"),
                ActiveItems = allInventory.Count(i => (i.Status ?? "Active") == "Active"),
                RecentSales = _context.Sales
                                    .OrderByDescending(s => s.TransactionDate)
                                    .Take(10)
                                    .Select(s => new {
                                        s.SaleID,
                                        s.TransactionDate,
                                        s.TotalAmount,
                                        PaymentMethod = s.PaymentMethod ?? "(unknown)",
                                        ProcessedBy = s.ProcessedBy
                                    }).ToList(),
                LowStockList = allInventory.Where(i => (i.Status ?? "Active") == "Low Stock").Take(5).ToList()
            };

            return View("~/Views/Admin/Dashboard.cshtml", dashboardData);
        }
       
        public IActionResult Inventory()
        {
            return RedirectToAction("InventoryItems", "Inventory");
        }

        public IActionResult Analytics()
        {
            return View("~/Views/Admin/Analytics.cshtml");
        }

        public IActionResult SalesReports()
        {
            return View("~/Views/Admin/SalesReports.cshtml");
        }

        public IActionResult InventoryReports()
        {
             return View("~/Views/Admin/InventoryReports.cshtml");
        }

         public IActionResult UserManagement()
        {
            return View("~/Views/Admin/UserManagement.cshtml");
        }

    }
}