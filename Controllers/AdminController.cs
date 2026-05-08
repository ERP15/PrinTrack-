using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PrintTrack.Controllers
{
    public class AdminController : Controller
    {
        [Authorize(Roles = "Admin")]
        public IActionResult Dashboard()
        {
            return View("~/Views/Admin/Dashboard.cshtml");
        }
        [Authorize(Roles = "Admin")]
        public IActionResult Inventory()
        {
            return View("~/Views/Admin/Inventory.cshtml");
        }

    }
}
