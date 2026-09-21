using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Newtonsoft.Json;
using System.Text;
using PrintTrack.Data;
using PrintTrack.Models;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AnalyticsController : Controller
    {
        private readonly ApplicationDBContext _context;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<AnalyticsController> _logger;

        public AnalyticsController(ApplicationDBContext context, IHttpClientFactory httpClientFactory, ILogger<AnalyticsController> logger)
        {
            _context = context;
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public async Task<IActionResult> AnalyticDashboard(string period = "today", DateTime? startDate = null, DateTime? endDate = null)
        {
            try
            {
                // Determine date range
                var (rangeStart, rangeEnd) = GetDateRange(period, startDate, endDate);

                // 1. KPI Metrics
                var kpiData = await CalculateKPIMetrics(rangeStart, rangeEnd);
                ViewBag.TotalSales = kpiData.TotalSales;
                ViewBag.PrintJobs = kpiData.PrintJobs;
                ViewBag.PagesUsed = kpiData.PagesUsed;
                ViewBag.Photocopies = kpiData.Photocopies;

                // 2. Sales Trend
                var salesTrend = await GetSalesTrend(rangeStart, rangeEnd);
                ViewBag.SalesTrend = JsonConvert.SerializeObject(salesTrend);

                // 3. Service Breakdown 
                var serviceBreakdown = await GetServiceBreakdown(rangeStart, rangeEnd);
                ViewBag.ServiceBreakdown = JsonConvert.SerializeObject(serviceBreakdown);

                // 4. Inventory Categories
                var inventoryDistribution = await GetInventoryCategoriesDistribution();
                ViewBag.InventoryDistribution = JsonConvert.SerializeObject(inventoryDistribution);

                // 5. Paper Consumption
                var paperConsumption = await GetPaperConsumption(rangeStart, rangeEnd);
                ViewBag.PaperConsumption = paperConsumption;

                // 6. Low Stock Items
                var lowStockItems = await GetLowStockItems();
                ViewBag.LowStockItems = lowStockItems;

                // 7. Top Selling Products
                var topProducts = await GetTopSellingProducts(rangeStart, rangeEnd);
                ViewBag.TopProducts = topProducts;

                // 8. Top Services
                var topServices = await GetTopServices(rangeStart, rangeEnd);
                ViewBag.TopServices = topServices;

                ViewBag.SelectedPeriod = period;
                ViewBag.StartDate = startDate?.ToString("yyyy-MM-dd");
                ViewBag.EndDate = endDate?.ToString("yyyy-MM-dd");

                return View("~/Views/Admin/Analytics.cshtml");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading analytics dashboard");
                ViewBag.ErrorMessage = "Unable to load analytics data.";
                return View("~/Views/Admin/Analytics.cshtml");
            }
        }

        private (DateTime, DateTime) GetDateRange(string period, DateTime? startDate, DateTime? endDate)
        {
            var today = DateTime.Now.Date;
            return period switch
            {
                "week" => (today.AddDays(-7), today.AddDays(1)),
                "month" => (today.AddMonths(-1), today.AddDays(1)),
                "quarter" => (today.AddMonths(-3), today.AddDays(1)),
                "year" => (today.AddYears(-1), today.AddDays(1)),
                "custom" when startDate.HasValue && endDate.HasValue => (startDate.Value, endDate.Value.AddDays(1)),
                _ => (today, today.AddDays(1)) 
            };
        }

        private async Task<dynamic> CalculateKPIMetrics(DateTime startDate, DateTime endDate)
        {
            var salesInRange = _context.Sales
                .Where(s => s.TransactionDate >= startDate && s.TransactionDate < endDate);

            var salesDetailsInRange = _context.SalesDetails
                .Where(sd => salesInRange.Any(s => s.SaleID == sd.SaleID));

            decimal totalSales = await salesInRange.SumAsync(s => s.TotalAmount);
            
            int printJobs = await salesDetailsInRange
                .Where(sd => sd.ServiceType == "Printing")
                .CountAsync();
            
            int pagesUsed = await salesDetailsInRange
                .Where(sd => sd.ServiceType == "Printing")
                .SumAsync(sd => sd.Quantity);
            
            int photocopies = await salesDetailsInRange
                .Where(sd => sd.ServiceType == "Photocopy")
                .CountAsync();

            return new { TotalSales = totalSales, PrintJobs = printJobs, PagesUsed = pagesUsed, Photocopies = photocopies };
        }

        private async Task<List<Dictionary<string, object>>> GetSalesTrend(DateTime startDate, DateTime endDate)
        {
            var trend = await _context.Sales
                .Where(s => s.TransactionDate >= startDate && s.TransactionDate < endDate)
                .GroupBy(s => s.TransactionDate.Date)
                .Select(g => new
                {
                    Date = g.Key,
                    TotalSales = g.Sum(x => x.TotalAmount)
                })
                .OrderBy(x => x.Date)
                .ToListAsync();

            return trend
                .Select(x => new Dictionary<string, object>
                {
                    { "Date", x.Date },
                    { "TotalSales", x.TotalSales }
                })
                .ToList();
        }

        private async Task<List<Dictionary<string, object>>> GetServiceBreakdown(DateTime startDate, DateTime endDate)
        {
            var totalServices = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID && 
                       s.TransactionDate >= startDate && 
                       s.TransactionDate < endDate))
                .CountAsync();

            if (totalServices == 0)
            {
                return new List<Dictionary<string, object>>();
            }

            var breakdown = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID && 
                       s.TransactionDate >= startDate && 
                       s.TransactionDate < endDate))
                .Where(sd => !string.IsNullOrEmpty(sd.ServiceType))
                .GroupBy(sd => sd.ServiceType)
                .Select(g => new
                {
                    ServiceType = g.Key,
                    Count = g.Count(),
                    Percentage = (g.Count() * 100.0 / totalServices)
                })
                .ToListAsync();

            return breakdown
                .Select(x => new Dictionary<string, object>
                {
                    { "ServiceType", x.ServiceType },
                    { "Count", x.Count },
                    { "Percentage", x.Percentage }
                })
                .ToList();
        }

        private async Task<List<Dictionary<string, object>>> GetInventoryCategoriesDistribution()
        {
            var categoriesDistribution = await _context.Inventory
                .Include(i => i.Category)
                .Where(i => i.Category != null)
                .GroupBy(i => i.Category.CategoryName)
                .Select(g => new
                {
                    Category = g.Key,
                    Count = g.Count(),
                    TotalQuantity = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.Count)
                .ToListAsync();

            return categoriesDistribution
                .Select(x => new Dictionary<string, object>
                {
                    { "Category", x.Category ?? "Unknown" },
                    { "Count", x.Count },
                    { "TotalQuantity", x.TotalQuantity }
                })
                .ToList();
        }

        private async Task<List<dynamic>> GetPaperConsumption(DateTime startDate, DateTime endDate)
        {
            var consumption = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID && s.TransactionDate >= startDate && s.TransactionDate < endDate))
                .Where(sd => sd.ItemID.HasValue)
                .Join(_context.Inventory, sd => sd.ItemID, i => i.ItemID, (sd, i) => new { sd, i })
                .GroupBy(x => x.i.ItemName)
                .Select(g => new
                {
                    ItemName = g.Key,
                    TotalQuantity = g.Sum(x => x.sd.Quantity)
                })
                .OrderByDescending(x => x.TotalQuantity)
                .Take(5)
                .ToListAsync();

            return consumption.Cast<dynamic>().ToList();
        }

        private async Task<List<dynamic>> GetLowStockItems()
        {
            var lowStock = await _context.Inventory
                .Where(i => i.Status == "Low Stock" || i.Status == "Out of Stock")
                .Select(i => new
                {
                    ItemName = i.ItemName,
                    Quantity = i.Quantity,
                    ReorderLevel = i.ReorderLevel,
                    Status = i.Status
                })
                .OrderBy(x => x.Quantity)
                .Take(10)
                .ToListAsync();

            return lowStock.Cast<dynamic>().ToList();
        }

        private async Task<List<dynamic>> GetTopSellingProducts(DateTime startDate, DateTime endDate)
        {
            var topProducts = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID && s.TransactionDate >= startDate && s.TransactionDate < endDate))
                .Where(sd => sd.ItemID.HasValue && sd.ServiceType == null)
                .Include(sd => sd.Item)
                .ToListAsync();

            var validItems = topProducts
                .Where(x => x.Item != null && !string.IsNullOrEmpty(x.Item.ItemName))
                .ToList();

            if (!validItems.Any())
            {
                return new List<dynamic>();
            }

            var result = validItems
                .GroupBy(x => x.ItemID)
                .Select(g => new
                {
                    ItemID = g.Key ?? 0,
                    ItemName = g.FirstOrDefault()?.Item?.ItemName ?? "Unknown Item",
                    TotalSold = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.TotalSold)
                .Take(5)
                .Cast<dynamic>()
                .ToList();

            return result;
        }

        private async Task<List<dynamic>> GetTopServices(DateTime startDate, DateTime endDate)
        {
            var topServices = await _context.SalesDetails
                .Where(sd => _context.Sales.Any(s => s.SaleID == sd.SaleID && 
                       s.TransactionDate >= startDate && 
                       s.TransactionDate < endDate))
                .Where(sd => !string.IsNullOrEmpty(sd.ServiceType))
                .GroupBy(sd => sd.ServiceType)
                .Select(g => new
                {
                    ServiceType = g.Key,
                    Count = g.Count()
                })
                .OrderByDescending(x => x.Count)
                .Take(5)
                .ToListAsync();

            return topServices.Cast<dynamic>().ToList();
        }

        public async Task<IActionResult> Forecast()
        {
            try
            {
                var salesData = _context.Sales
                    .GroupBy(s => s.TransactionDate.Date)
                    .Select(g => new
                    {
                        ds = g.Key.ToString("yyyy-MM-dd"),
                        y = g.Sum(x => x.TotalAmount)
                    }).ToList();

                var jsonData = JsonConvert.SerializeObject(salesData);
                var client = _httpClientFactory.CreateClient("FoecastApi");
                var content = new StringContent(jsonData, Encoding.UTF8, "application/json");

                var response = await client.PostAsync("forecast", content);

                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync();
                    _logger.LogWarning("Forecast API returned {StatusCode}: {Body}", response.StatusCode, body);
                    ViewBag.ForecastError = $"Forecast API returned {response.StatusCode}";
                }
                else
                {
                    var result = await response.Content.ReadAsStringAsync();
                    ViewBag.ForecastData = result;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling Forecast API");
                ViewBag.ForecastError = "Unable to retrieve forecast data.";
            }

            return View();
        }

        public IActionResult TopProducts()
        {
            var topProducts = _context.SalesDetails
                .Where(sd => sd.ItemID.HasValue && sd.ServiceType == null)
                .Include(sd => sd.Item)
                .ToList()
                .GroupBy(x => x.ItemID)
                .Select(g => new
                {
                    ItemID = g.Key,
                    ItemName = g.First().Item.ItemName,
                    TotalSold = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.TotalSold)
                .Take(5)
                .Cast<dynamic>()
                .ToList();

            return Json(topProducts);
        }
    }
}
