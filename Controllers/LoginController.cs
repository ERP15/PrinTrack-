using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Models;
using PrintTrack.Data;
using Microsoft.EntityFrameworkCore;

namespace PrintTrack.Controllers
{
    public class LoginController : Controller
    {
        private readonly ApplicationDBContext _context;

        public LoginController(ApplicationDBContext context)
        {
            _context = context;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Dashboard", "Admin");
            }

            return View(new User());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string UserName, string password, string role, bool rememberMe = false)
        {
            if (string.IsNullOrWhiteSpace(UserName ) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(role))
            {
                ModelState.AddModelError(string.Empty, "Please fill in all fields.");
                return View(new User());
            }

            var auth_user = await _context.Users
                .FirstOrDefaultAsync(users => (users.user_email == UserName || users.username == UserName) && users.user_role == role);


            if (auth_user == null || !BCrypt.Net.BCrypt.Verify(password, auth_user.password))
            {
                ModelState.AddModelError(string.Empty, "Invalid username, password, or role.");
                return View(new User());
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, auth_user.username),
                new Claim(ClaimTypes.Email, auth_user.user_email),
                new Claim(ClaimTypes.Role, auth_user.user_role)
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

            var authProperties = new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = rememberMe ? DateTimeOffset.UtcNow.AddDays(30) : DateTimeOffset.UtcNow.AddHours(2)
            };

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                authProperties);

            return RedirectToAction("Dashboard", "Admin");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login", "Login");
        }
    }
}



