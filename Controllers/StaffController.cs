using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Models;
using System.Diagnostics;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Staff")]
    public class StaffController : Controller
    {
        private readonly ILogger<StaffController> _logger;

        public StaffController(ILogger<StaffController> logger)
        {
            _logger = logger;
        } 
        public IActionResult Sales()
        {
            return View("~/Views/Staff/Sales.cshtml");
        }
        public IActionResult SalesReport()
        {
            return View("~/Views/Staff/SalesReport.cshtml");
        }
        public IActionResult TransactionHistory()
        {
            return View("~/Views/Staff/TransactionHistory.cshtml");
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}