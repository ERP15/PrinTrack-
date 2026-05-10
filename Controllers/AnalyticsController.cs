using Microsoft.AspNetCore.Mvc;

namespace PrintTrack.Controllers
{
    public class AnalyticsController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
