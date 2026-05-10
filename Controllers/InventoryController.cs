using Microsoft.AspNetCore.Mvc;

namespace PrintTrack.Controllers
{
    public class InventoryController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
