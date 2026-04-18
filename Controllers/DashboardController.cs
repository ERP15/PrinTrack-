using Microsoft.AspNetCore.Mvc;

namespace PrintTrack.Controllers
{
    public class DashboardController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
