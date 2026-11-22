using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using PrintTrack.Models;
using System.Diagnostics;
using Rotativa.AspNetCore;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Staff")]
    public class StaffController : Controller
    {
        private readonly ILogger<StaffController> _logger;
        private readonly ApplicationDBContext _context;

        public StaffController(ILogger<StaffController> logger, ApplicationDBContext context)
        {
            _logger = logger;
            _context = context;
        } 
        public IActionResult Sales()
        {
            return View("~/Views/Staff/Sales.cshtml");
        }
        public async Task<IActionResult> StaffSalesReport(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var querySales = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .ThenInclude(i => i.CategoryNavigation)
                .Include(s => s.ProcessedByUser)
                .AsQueryable();

            // Apply date filters - work independently
            if (startDate.HasValue)
            {
                // If only start date is provided, filter from start date onwards
                querySales = querySales.Where(s => s.TransactionDate.Date >= startDate.Value.Date);
            }

            if (endDate.HasValue)
            {
                // Add one day to endDate to include the entire day
                var endOfDay = endDate.Value.Date.AddDays(1).AddTicks(-1);
                querySales = querySales.Where(s => s.TransactionDate <= endOfDay);
            }

            // Apply payment method filter only if specified
            if (!string.IsNullOrWhiteSpace(paymentMethod) &&
                !paymentMethod.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                querySales = querySales.Where(s => s.PaymentMethod == paymentMethod.Trim());
            }

            var salesList = await querySales.OrderByDescending(s => s.TransactionDate).ToListAsync();

            // Calculate statistics
            var totalSales = salesList.Sum(s => s.TotalAmount);
            var transactionCount = salesList.Count;
            var averageSale = transactionCount > 0 ? totalSales / transactionCount : 0;
            var todaysSales = salesList.Where(s => s.TransactionDate.Date == DateTime.Today).Sum(s => s.TotalAmount);

            // Calculate payment method summaries
            var cashSales = salesList.Where(s => s.PaymentMethod == "Cash").Sum(s => s.TotalAmount);
            var gcashSales = salesList.Where(s => s.PaymentMethod == "GCash").Sum(s => s.TotalAmount);
            var creditSales = salesList.Where(s => s.PaymentMethod == "Credit").Sum(s => s.TotalAmount);

            var cashTransactions = salesList.Count(s => s.PaymentMethod == "Cash");
            var gcashTransactions = salesList.Count(s => s.PaymentMethod == "GCash");
            var creditTransactions = salesList.Count(s => s.PaymentMethod == "Credit");

            // Set ViewBag values - Overall Stats
            ViewBag.TotalSales = totalSales.ToString("N2");
            ViewBag.TransactionCount = transactionCount;
            ViewBag.AverageSale = averageSale.ToString("N2");
            ViewBag.TodaySales = todaysSales.ToString("N2");
            ViewBag.StartDate = startDate;
            ViewBag.EndDate = endDate;
            ViewBag.PaymentMethod = paymentMethod ?? "";

            // Set ViewBag values - Payment Method Summary
            ViewBag.CashSales = cashSales.ToString("N2");
            ViewBag.GCashSales = gcashSales.ToString("N2");
            ViewBag.CreditSales = creditSales.ToString("N2");
            ViewBag.CashTransactions = $"{cashTransactions} transactions";
            ViewBag.GCashTransactions = $"{gcashTransactions} transactions";
            ViewBag.CreditTransactions = $"{creditTransactions} transactions";

            return View("~/Views/Staff/StaffSalesReport.cshtml", salesList);
        }


        public IActionResult StaffSalesReportPDF(DateTime? startDate, DateTime? endDate, string paymentMethod)
        {
            var querySales = _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .ThenInclude(i => i.CategoryNavigation)
                .Include(s => s.ProcessedByUser)
                .AsQueryable();

            // Apply Start Date Filter
            if (startDate.HasValue)
            {
                querySales = querySales.Where(s =>
                    s.TransactionDate >= startDate.Value.Date);
            }

            // Apply End Date Filter
            if (endDate.HasValue)
            {
                var endOfDay = endDate.Value.Date
                    .AddDays(1)
                    .AddTicks(-1);

                querySales = querySales.Where(s =>
                    s.TransactionDate <= endOfDay);
            }

            // Apply Payment Method Filter
            if (!string.IsNullOrWhiteSpace(paymentMethod) &&
                !paymentMethod.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                paymentMethod = paymentMethod.Trim();

                querySales = querySales.Where(s =>
                    s.PaymentMethod == paymentMethod);
            }

            var salesList = querySales.OrderByDescending(s => s.TransactionDate).ToList();

            var viewModel = new SalesReportViewModel
            {
                Sales = salesList,
                StartDate = startDate,
                EndDate = endDate,
                PaymentMethod = paymentMethod ?? ""
            };

            return new Rotativa.AspNetCore.ViewAsPdf("~/Views/Staff/StaffSalesReportPDF.cshtml", viewModel)
            {
                FileName = $"SalesReport_{DateTime.Now:yyyyMMdd}.pdf",
                PageSize = Rotativa.AspNetCore.Options.Size.A4,
                PageOrientation = Rotativa.AspNetCore.Options.Orientation.Landscape,
                PageMargins = new Rotativa.AspNetCore.Options.Margins(10, 10, 10, 10)
            };
        }


        public async Task<IActionResult> TransactionHistory()
        {
            var transcations = await _context.Sales
                .OrderByDescending(s => s.TransactionDate)
                .ToListAsync();

            return View("~/Views/Staff/TransactionHistory.cshtml", transcations);
        }

        public async Task<IActionResult> TransactionDetails(int id)
        {
            var sale = await _context.Sales
                .Include(s => s.SalesDetails)
                .ThenInclude(sd => sd.Item)
                .FirstOrDefaultAsync(s => s.SaleID == id);
            if (sale == null)
            {
                return NotFound();
            }
            return View("~/Views/Staff/TransactionDetails.cshtml", sale);
        }


        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}