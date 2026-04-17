using Microsoft.AspNetCore.Mvc;

namespace PrintTrack.Controllers
{
    public class LoginController : Controller
    {
        public IActionResult Login()
        {
            return View();
        }
    }
}



