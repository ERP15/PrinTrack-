using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.Text;
using PrintTrack.Data;
using PrintTrack.Models;
using Microsoft.Extensions.Logging;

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
                .GroupBy(s => s.ItemID)
                .Select(g => new
                {
                    ItemID = g.Key,
                    TotalSold = g.Sum(x => x.Quantity)
                })
                .OrderByDescending(x => x.TotalSold)
                .Take(5)
                .ToList();

            return Json(topProducts);
        }
    }
}
