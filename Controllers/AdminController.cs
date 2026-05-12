using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PrintTrack.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        public IActionResult Dashboard()
        {
            return View("~/Views/Admin/Dashboard.cshtml");
        }
       
        public IActionResult Inventory()
        {
            return View("~/Views/Admin/Inventory/InventoryItems.cshtml");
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
