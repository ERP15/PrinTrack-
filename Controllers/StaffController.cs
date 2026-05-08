using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Models;
using System.Diagnostics;

namespace PrintTrack.Controllers
{
    public class StaffController : Controller
    {
        private readonly ILogger<StaffController> _logger;

        public StaffController(ILogger<StaffController> logger)
        {
            _logger = logger;
        }
        [Authorize(Roles = "Staff")]
        public IActionResult Index()
        {
            return View("~/Views/Staff/Index.cshtml");
        }
        [Authorize(Roles = "Staff")]
        public IActionResult Privacy()
        {
            return View("~/Views/Staff/Privacy.cshtml");
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}