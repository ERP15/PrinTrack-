using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Services;
using PrintTrack.Models;
using Rotativa.AspNetCore;
using System.Net.Mail;
using System.Text;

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
            var allInventory = _context.Inventory.Include(i => i.CategoryNavigation).ToList();
            var today = DateTime.Now;
            var thirtyDaysFromNow = today.AddDays(30);

            // Get credit sales data
            var creditSales = _context.Sales
                .Where(s => s.PaymentMethod == "Credit")
                .ToList();

            var upcomingCollections = creditSales
                .Where(s => s.DueDate > today && s.DueDate <= thirtyDaysFromNow && s.PaymentStatus != "Paid")
                .OrderBy(s => s.DueDate)
                .ToList();

            var overdueCollections = creditSales
                .Where(s => s.DueDate < today && s.PaymentStatus != "Paid")
                .OrderBy(s => s.DueDate)
                .ToList();

            var dashboardData = new
            {
                TotalInventoryValue = allInventory.Sum(i => i.Quantity * i.UnitPrice),
                TotalItems = allInventory.Sum(i => i.Quantity),
                LowStockItems = allInventory.Count(i => (i.Status ?? "Active") == "Low Stock"),
                ActiveItems = allInventory.Count(i => (i.Status ?? "Active") == "Active"),
                RecentSales = _context.Sales
                                    .Include(s => s.ProcessedByUser)
                                    .OrderByDescending(s => s.TransactionDate)
                                    .Take(10)
                                    .Select(s => new
                                    {
                                        s.SaleID,
                                        s.TransactionDate,
                                        s.TotalAmount,
                                        PaymentMethod = s.PaymentMethod ?? "(unknown)",
                                        ProcessedByUsername = s.ProcessedByUser.username ?? "Unknown"
                                    }).ToList(),
                LowStockList = allInventory.Where(i => (i.Status ?? "Active") == "Low Stock").Take(5).ToList(),
                UpcomingCollections = upcomingCollections.Select(s => new
                {
                    s.SaleID,
                    s.ClientName,
                    s.TotalAmount,
                    s.DueDate,
                    DaysUntilDue = (s.DueDate - today)?.Days ?? 0,
                    s.PaymentStatus
                }).ToList(),
                OverdueCollections = overdueCollections.Select(s => new
                {
                    s.SaleID,
                    s.ClientName,
                    s.TotalAmount,
                    s.DueDate,
                    DaysOverdue = (today - s.DueDate)?.Days ?? 0,
                    s.PaymentStatus
                }).ToList(),
                TotalCreditSales = creditSales.Sum(s => s.TotalAmount),
                TotalCollectedAmount = creditSales.Where(s => s.PaymentStatus == "Paid").Sum(s => s.TotalAmount)
            };

            return View("~/Views/Admin/Dashboard.cshtml", dashboardData);
        }

        public IActionResult Inventory()
        {
            return RedirectToAction("InventoryItems", "Inventory");
        }

        public IActionResult SalesReports(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var querySales = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .Include(s => s.ProcessedByUser)
                .AsQueryable();

            // Apply date filters - work independently
            if (startDate.HasValue)
            {
                // If only start date is provided, filter from start date to today
                querySales = querySales.Where(s => s.TransactionDate.Date >= startDate.Value.Date);
            }

            if (endDate.HasValue)
            {
                // Add one day to endDate to include the entire day
                var endDatePlusOne = endDate.Value.AddDays(1).Date;
                querySales = querySales.Where(s => s.TransactionDate.Date < endDatePlusOne);
            }

            // Apply payment method filter only if specified
            if (!string.IsNullOrWhiteSpace(paymentMethod))
            {
                querySales = querySales.Where(s => s.PaymentMethod == paymentMethod);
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
            ViewBag.PaymentMethod = paymentMethod ?? "";
            
            return View("~/Views/Admin/SalesReports.cshtml", salesReports);
        }

        public IActionResult SalesReportPDF(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var querySalesPDF = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .Include(s => s.ProcessedByUser)
                .AsQueryable();

            if (startDate.HasValue)
            {
                querySalesPDF = querySalesPDF.Where(s => s.TransactionDate.Date >= startDate.Value.Date);
            }

            if (endDate.HasValue)
            {
                querySalesPDF = querySalesPDF.Where(s => s.TransactionDate.Date <= endDate.Value.Date);
            }

            if (!startDate.HasValue && !endDate.HasValue)
            {
                ViewBag.Warning = "Please select a date range to filter the sales reports.";
            }
            
            // ✅ FIX: Only filter by payment method if it's NOT empty (empty = all payment methods)
            if (!string.IsNullOrWhiteSpace(paymentMethod))
            {
                querySalesPDF = querySalesPDF.Where(s => s.PaymentMethod == paymentMethod);
            }

            var salesReports = querySalesPDF
                .OrderByDescending(s => s.TransactionDate)
                .ToList();

            var viewModel = new SalesReportViewModel
            {
                Sales = salesReports,
                StartDate = startDate,
                EndDate = endDate,
                PaymentMethod = paymentMethod
            };

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Admin/SalesReportPDF.cshtml", viewModel)
            {
                FileName = $"SalesReport_{DateTime.Now:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(20, 20, 40, 20),
                CustomSwitches = "--footer-center \"Page [page] of [topage]\" --footer-font-size \"10\" --footer-spacing 5 --footer-line"
            };
        }

        public IActionResult InventoryReports(string status, string category)
        {
            var queryInventory = _context.Inventory
                .Include(i => i.CategoryNavigation)
                .AsQueryable();

            if (!string.IsNullOrEmpty(status))
            {
                queryInventory = queryInventory.Where(i => i.Status == status);
            }

            if (!string.IsNullOrEmpty(category))
            {
                queryInventory = queryInventory.Where(i => i.Category != null && i.Category == category);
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


        public IActionResult CreditCollections(string tab = "unpaid")
        {
            var creditSales = _context.Sales
                .Where(s => s.PaymentMethod == "Credit")
                .OrderBy(s => s.DueDate)
                .ToList()  // Execute query in database FIRST
                .Select(s => new CreditSaleDto
                {
                    SaleID = s.SaleID,
                    ClientName = s.ClientName,
                    TotalAmount = s.TotalAmount,
                    DueDate = s.DueDate,
                    PaymentStatus = s.PaymentStatus,
                    TransactionDate = s.TransactionDate,
                    // Calculate days AFTER fetching from database
                    DaysOverdue = s.PaymentStatus != "Paid" && s.DueDate.HasValue && s.DueDate.Value.Date < DateTime.Now.Date
                        ? (int)(DateTime.Now.Date - s.DueDate.Value.Date).TotalDays
                        : (int?)null,
                    DaysUntilDue = s.DueDate.HasValue && s.DueDate.Value.Date > DateTime.Now.Date
                        ? (int)(s.DueDate.Value.Date - DateTime.Now.Date).TotalDays
                        : (int?)null
                })
                .ToList();

            ViewBag.ActiveTab = tab;
            return View("~/Views/Admin/CreditCollections.cshtml", creditSales);
        }

        public async Task<IActionResult> AuditLogs(DateTime? startDate, DateTime? endDate)
        {
            var logs = BuildAuditLogQuery(startDate, endDate);
            ViewBag.StartDate = startDate;
            ViewBag.EndDate = endDate;
            return View("~/Views/Admin/AuditLogs.cshtml", await logs.ToListAsync());
        }

        public async Task<IActionResult> ExportAuditLogsToExcel(DateTime? startDate, DateTime? endDate)
        {
            var logs = await BuildAuditLogQuery(startDate, endDate).ToListAsync();
            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Audit Logs");
            worksheet.Cell(1, 1).Value = "Date and Time";
            worksheet.Cell(1, 2).Value = "User";
            worksheet.Cell(1, 3).Value = "Action";

            for (var index = 0; index < logs.Count; index++)
            {
                var row = index + 2;
                worksheet.Cell(row, 1).Value = logs[index].DateTime;
                worksheet.Cell(row, 1).Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
                worksheet.Cell(row, 2).Value = logs[index].User?.username ?? "System";
                worksheet.Cell(row, 3).Value = logs[index].Action ?? string.Empty;
            }

            worksheet.Row(1).Style.Font.Bold = true;
            worksheet.Columns().AdjustToContents();
            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return File(stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"AuditLogs_{DateTime.Now:yyyyMMddHHmmss}.xlsx");
        }

        public async Task<IActionResult> ExportAuditLogsToCsv(DateTime? startDate, DateTime? endDate)
        {
            var logs = await BuildAuditLogQuery(startDate, endDate).ToListAsync();
            var csv = new StringBuilder("Date and Time,User,Action\r\n");
            foreach (var log in logs)
            {
                csv.AppendLine(string.Join(",",
                    CsvValue(log.DateTime.ToString("yyyy-MM-dd HH:mm:ss")),
                    CsvValue(log.User?.username ?? "System"),
                    CsvValue(log.Action ?? string.Empty)));
            }

            return File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv",
                $"AuditLogs_{DateTime.Now:yyyyMMddHHmmss}.csv");
        }

        public async Task<IActionResult> AuditLogsPdf(DateTime? startDate, DateTime? endDate)
        {
            var viewModel = new AuditLogReportViewModel
            {
                Logs = await BuildAuditLogQuery(startDate, endDate).ToListAsync(),
                StartDate = startDate,
                EndDate = endDate,
                GeneratedAt = DateTime.Now
            };

            return new ViewAsPdf("~/Views/Admin/AuditLogsPDF.cshtml", viewModel)
            {
                FileName = $"AuditLogs_{viewModel.GeneratedAt:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(20, 20, 40, 20),
                CustomSwitches = "--footer-center \"Page [page] of [topage]\" --footer-font-size \"10\" --footer-spacing 5 --footer-line"
            };
        }

        private IQueryable<AuditLog> BuildAuditLogQuery(DateTime? startDate, DateTime? endDate)
        {
            var query = _context.AuditLogs
                .Include(log => log.User)
                .AsQueryable();

            if (startDate.HasValue)
            {
                query = query.Where(log => log.DateTime >= startDate.Value.Date);
            }

            if (endDate.HasValue)
            {
                query = query.Where(log => log.DateTime < endDate.Value.Date.AddDays(1));
            }

            return query.OrderByDescending(log => log.DateTime);
        }

        private static string CsvValue(string value)
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        [HttpPost]
        public IActionResult UpdateCreditCollectionStatus(int SaleID, string status)
        {
            try 
            { 
                var sale = _context.Sales.Find(SaleID);
                if (sale == null)
                {
                   return Json(new { success = false, message = "Sale not found." });
                }

                if (!new[] { "Paid", "Partial","Unpaid" }.Contains(status))
                {
                    return Json(new { success = false, message = "Invalid status value." });
                }

                sale.PaymentStatus = status ;
                _context.SaveChanges();
                AddAuditLog($"Updated payment status for sale #{SaleID} to {status}.");
                _context.SaveChanges();

                return Json(new { success = true, message = $"Payment status updated to {status}." });
            }
            catch 
            {
                // Log the exception (ex) here if needed
                return Json(new { success = false, message = "An error occurred while updating the payment status." });
            }
        }

        private void AddAuditLog(string action)
        {
            var userId = User.FindFirst("UserId")?.Value;
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = int.TryParse(userId, out var id) ? id : null,
                Action = action,
                DateTime = DateTime.Now
            });
        }


        [HttpGet]
        public async Task<IActionResult> ExportSalesToExcel(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var querySales = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .Include(s => s.ProcessedByUser)
                .AsQueryable();

            // Apply date filtering
            if (startDate.HasValue)
            {
                querySales = querySales.Where(s => s.TransactionDate >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                querySales = querySales.Where(s => s.TransactionDate <= endOfDay);
            }
            if (!string.IsNullOrEmpty(paymentMethod))
            {
                querySales = querySales.Where(s => s.PaymentMethod == paymentMethod);
            }

            var sales = await querySales.OrderByDescending(s => s.TransactionDate).ToListAsync();

            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("Sales");
                worksheet.Cell(1, 1).Value = "Sale ID";
                worksheet.Cell(1, 2).Value = "Transaction Date";
                worksheet.Cell(1, 3).Value = "Total Amount";
                worksheet.Cell(1, 4).Value = "Processed By";
                worksheet.Cell(1, 5).Value = "Payment Method";
                worksheet.Cell(1, 6).Value = "Payment Status";
                worksheet.Cell(1, 7).Value = "Client Name";

                int row = 2;
                foreach (var sale in sales)
                {
                    worksheet.Cell(row, 1).Value = sale.SaleID;
                    worksheet.Cell(row, 2).Value = sale.TransactionDate.ToString("yyyy-MM-dd HH:mm:ss");
                    worksheet.Cell(row, 3).Value = sale.TotalAmount;
                    worksheet.Cell(row, 4).Value = sale.ProcessedByUser?.username ?? "N/A";
                    worksheet.Cell(row, 5).Value = sale.PaymentMethod;
                    worksheet.Cell(row, 6).Value = sale.PaymentStatus;
                    worksheet.Cell(row, 7).Value = sale.ClientName ?? "N/A";
                    row++;
                }

                worksheet.Columns().AdjustToContents();

                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    var contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                    var fileName = $"Sales_{DateTime.Now:yyyyMMddHHmmss}.xlsx";
                    return File(stream.ToArray(), contentType, fileName);
                }
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportSalesToCsv(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var querySales = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .Include(s => s.ProcessedByUser)
                .AsQueryable();

            // Apply date filtering
            if (startDate.HasValue)
            {
                querySales = querySales.Where(s => s.TransactionDate >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                querySales = querySales.Where(s => s.TransactionDate <= endOfDay);
            }

            // Apply payment method filtering
            if (!string.IsNullOrEmpty(paymentMethod))
            {
                querySales = querySales.Where(s => s.PaymentMethod == paymentMethod);
            }

            var sales = await querySales.OrderByDescending(s => s.TransactionDate).ToListAsync();

            var csv = new StringBuilder();
            csv.AppendLine("Sale ID,Transaction Date,Total Amount,Processed By,Payment Method,Payment Status,Client Name");

            foreach (var sale in sales)
            {
                csv.AppendLine($"\"{sale.SaleID}\",\"{sale.TransactionDate:yyyy-MM-dd HH:mm:ss}\",\"{sale.TotalAmount}\",\"{sale.ProcessedByUser?.username ?? "N/A"}\",\"{sale.PaymentMethod}\",\"{sale.PaymentStatus}\",\"{sale.ClientName ?? "N/A"}\"");
            }

            var contentType = "text/csv";
            var fileName = $"Sales_{DateTime.Now:yyyyMMddHHmmss}.csv";
            return File(Encoding.UTF8.GetBytes(csv.ToString()), contentType, fileName);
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
            user.username = user.username?.Trim() ?? string.Empty;
            user.user_email = user.user_email?.Trim() ?? string.Empty;
            ModelState.Remove(nameof(user.password));
            ValidateUser(user, null, true);

            if (ModelState.IsValid)
            { 
                user.password = BCrypt.Net.BCrypt.HashPassword(user.password);
                user.MustChangePassword = true;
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
            updateUser.username = updateUser.username?.Trim() ?? string.Empty;
            updateUser.user_email = updateUser.user_email?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(updateUser.password))
            {
                ModelState.Remove(nameof(PrintTrack.Models.User.password));
            }
            var existingUser = _context.Users.Find(updateUser.Id);

            if (existingUser == null)
            {
                return NotFound();
            }

            ValidateUser(updateUser, updateUser.Id, false);
            if (!ModelState.IsValid)
            {
                return View("~/Views/Admin/User_Management/EditUser.cshtml", updateUser);
            }

            try
            {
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

            catch 
            {
                ModelState.AddModelError(string.Empty, "An error occurred while updating the user.");
                return View("~/Views/Admin/User_Management/EditUser.cshtml", updateUser);
            }
         
        }

        private void ValidateUser(User user, int? excludedUserId, bool passwordRequired)
        {
            if (string.IsNullOrWhiteSpace(user.username) || user.username.Trim().Length < 3)
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.username), "Username must be at least 3 characters.");
            }
            else if (user.username.Trim().Length > 50)
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.username), "Username must not exceed 50 characters.");
            }

            if (string.IsNullOrWhiteSpace(user.user_email))
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.user_email), "Email is required.");
            }
            else
            {
                try
                {
                    _ = new MailAddress(user.user_email.Trim());
                }
                catch (FormatException)
                {
                    ModelState.AddModelError(nameof(PrintTrack.Models.User.user_email), "Enter a valid email address.");
                }
            }

            if (string.IsNullOrWhiteSpace(user.user_role) ||
                (user.user_role != "Admin" && user.user_role != "Staff"))
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.user_role), "Select a valid role.");
            }

            var normalizedUsername = user.username?.Trim();
            var normalizedEmail = user.user_email?.Trim();
            if (_context.Users.Any(existing =>
                    existing.Id != excludedUserId &&
                    (existing.username.ToUpper() == normalizedUsername!.ToUpper() ||
                     existing.user_email.ToUpper() == normalizedEmail!.ToUpper())))
            {
                ModelState.AddModelError(string.Empty, "Username or email is already in use.");
            }

            if (passwordRequired && string.IsNullOrWhiteSpace(user.password))
            {
                ModelState.AddModelError(nameof(PrintTrack.Models.User.password), "Password is required.");
            }

        }

        // POST: Admin/DeleteUser
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteUser(int id)
        {
            var user = _context.Users.Find(id);

            if (user == null)
            {
                return NotFound();
            }

            try
            {
                _context.Users.Remove(user);
                _context.SaveChanges();

                TempData["SuccessMessage"] = "User successfully deleted.";
            }
            catch (DbUpdateException)
            {
                TempData["ErrorMessage"] =
                    "Unable to delete this user because the account may be associated with existing records.";
            }

            return RedirectToAction(nameof(User_Management));
        }

        [HttpPost]
        public async Task<IActionResult> BackupDatabase()
        {
            try
            {
                var backupService = HttpContext.RequestServices.GetRequiredService<IDatabaseBackupService>();
                var result = await backupService.BackupDatabaseAsync();

                if (result.Success)
                {
                    AddAuditLog($"Database backup completed successfully. File: {result.File}");
                    _context.SaveChanges();
                    return Json(new { success = true, message = $"Database backed up successfully: {result.File}", timestamp = result.Timestamp });
                }
                else
                {
                    return Json(new { success = false, message = $"Backup failed: {result.Error}" });
                }
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = $"Error during backup: {ex.Message}" });
            }
        }
    }
}