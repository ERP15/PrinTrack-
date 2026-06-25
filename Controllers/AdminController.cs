using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using PrintTrack.Data;
using PrintTrack.Models;
using Rotativa.AspNetCore;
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
                                    .Select(s => new
                                    {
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
          
            var lowStockItems = _context.Inventory
                .Where(i => i.Quantity <= i.ReorderLevel)
                .ToList();

            
            var topProducts = _context.SalesDetails
                .GroupBy(s => s.ItemID)
                .Select(g => new
                {
                    ItemID = g.Key,
                    TotalSold = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.TotalSold)
                .Take(5)
                .ToList();

            
            var salesTrend = _context.Sales
                .GroupBy(s => s.TransactionDate.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    TotalSales = g.Sum(x => x.TotalAmount)
                })
                .OrderBy(x => x.Date)
                .ToList();

            
            var inventoryDistribution = _context.Inventory
                .GroupBy(i => i.Category)
                .Select(g => new
                {
                    Category = g.Key,
                    Count = g.Count()
                })
                .ToList();

            ViewBag.LowStockItems = lowStockItems;
            ViewBag.TopProducts = topProducts;
            ViewBag.SalesTrend = salesTrend;
            ViewBag.InventoryDistribution = inventoryDistribution;
            return View("~/Views/Admin/Analytics.cshtml");
        }

        public IActionResult SalesReports(DateTime? startDate, DateTime? endDate)
        {

            var querySales = _context.Sales.AsQueryable();

            if (startDate.HasValue)
            {
                querySales = querySales.Where(s => s.TransactionDate >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                querySales = querySales.Where(s => s.TransactionDate <= endOfDay);
            }

            if (!startDate.HasValue && !endDate.HasValue)
            {
                ViewBag.Warning = "Please select a date range to filter the sales reports.";
            }


            var salesReports = querySales
                               .OrderByDescending(s => s.TransactionDate)
                               .ToList();

            ViewBag.StartDate = startDate;
            ViewBag.EndDate = endDate;
            return View("~/Views/Admin/SalesReports.cshtml", salesReports);
        }

        public IActionResult SalesReportPDF(DateTime? startDate, DateTime? endDate)
        {

            var querySalesPDF = _context.Sales.AsQueryable();


            if (startDate.HasValue)
            {
                querySalesPDF = querySalesPDF.Where(s => s.TransactionDate >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                querySalesPDF = querySalesPDF.Where(s => s.TransactionDate <= endOfDay);
            }

            if (!startDate.HasValue && !endDate.HasValue)
            {
                ViewBag.Warning = "Please select a date range to filter the sales reports.";
            }

            var salesReports = querySalesPDF
                .OrderByDescending(s => s.TransactionDate)
                .ToList();

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Admin/SalesReportPDF.cshtml", salesReports)
            {
                FileName = $"SalesReport_{DateTime.Now:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Portrait,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(20, 20, 20, 20)
            };
        }

        public IActionResult InventoryReports(string status, string category)
        {
            var queryInventory = _context.Inventory.AsQueryable();

            if (!string.IsNullOrEmpty(status))
            {
                queryInventory = queryInventory.Where(i => i.Status == status);
            }

            if (!string.IsNullOrEmpty(category))
            {
                queryInventory = queryInventory.Where(i => i.Category != null && i.Category.CategoryName == category);
            }
            var inventoryReports = queryInventory
                                   .OrderBy(i => i.ItemName)
                                   .ToList();
            var query = _context.Sales.AsQueryable();


            return View("~/Views/Admin/InventoryReports.cshtml", inventoryReports);
        }

        public IActionResult User_Management()
        {
            var users = _context.Users.ToList();

            return View("~/Views/Admin/User_Management/UserManagement.cshtml", users);
        }

        //GET: Admin/CreateUser
        public IActionResult CreateUser()
        {
            return View("~/Views/Admin/User_Management/CreateUser.cshtml");

        }

        //POST: Admin/CreateUser
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreateUser(User user)
        {
            if (ModelState.IsValid)
            { 
                user.password = BCrypt.Net.BCrypt.HashPassword(user.password);
                _context.Users.Add(user);
                _context.SaveChanges();
                return RedirectToAction(nameof(User_Management));
            }
            return View("~/Views/Admin/User_Management/CreateUser.cshtml", user);
        }
        //GET: Admin/EditUser
        [HttpGet]
        public IActionResult EditUser(int id)
        {
            var user = _context.Users.Find(id);

            if (user == null)
            {
                return NotFound();
            }
            return View("~/Views/Admin/User_Management/EditUser.cshtml", user);
        }

        //POST: Admin/EditUser
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EditUser(User updateUser)
        {
            var existingUser = _context.Users.Find(updateUser.Id);

            if (existingUser == null)
            {
                return NotFound();
            }

            existingUser.username = updateUser.username;
            existingUser.user_email = updateUser.user_email;
            existingUser.user_role = updateUser.user_role;

            // Only update password when a new password is provided
            if (!string.IsNullOrWhiteSpace(updateUser.password))
            {
                existingUser.password = BCrypt.Net.BCrypt.HashPassword(updateUser.password);
            }

            _context.SaveChanges();

            return RedirectToAction(nameof(User_Management));
        }

       
    }
}