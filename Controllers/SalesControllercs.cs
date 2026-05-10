using Microsoft.AspNetCore.Mvc;

namespace PrintTrack.Controllers
{
    public class SalesControllercs : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
