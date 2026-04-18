using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Models;

namespace PrintTrack.Controllers
{
    public class LoginController : Controller
    {
        private static readonly List<(string Email, string Username, string Password, string Role)> DemoUsers =
        [
            ("admin@printtrack.local", "admin", "admin123", "admin"),
            ("cashier@printtrack.local", "cashier1", "cashier123", "cashier"),
            ("staff@printtrack.local", "staff1", "staff123", "staff")
        ];

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Dashboard");
            }

            return View(new User());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password, string role, bool rememberMe = false)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(role))
            {
                ModelState.AddModelError(string.Empty, "Please fill in all fields.");
                return View(new User());
            }

            var foundUser = DemoUsers.FirstOrDefault(users =>
                (users.Email.Equals(username, StringComparison.OrdinalIgnoreCase) ||
                 users.Username.Equals(username, StringComparison.OrdinalIgnoreCase)) &&
                users.Password == password &&
                users.Role.Equals(role, StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrEmpty(foundUser.Username))
            {
                ModelState.AddModelError(string.Empty, "Invalid username/email, password, or role.");
                return View(new User());
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, foundUser.Username),
                new(ClaimTypes.Email, foundUser.Email),
                new(ClaimTypes.Role, foundUser.Role)
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

            var authProperties = new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = rememberMe
                    ? DateTimeOffset.UtcNow.AddDays(30)
                    : DateTimeOffset.UtcNow.AddHours(2)
            };

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                authProperties);

            return RedirectToAction("Index", "Dashboard");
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



