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
                if (User.IsInRole("Admin")) { 
                    return RedirectToAction("Dashboard", "Admin");
                }
                else if (User.IsInRole("Staff"))
                {
                    return RedirectToAction("Index", "Staff");
                }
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

            var auth_user = await _context.Users
                .FirstOrDefaultAsync(users => (users.user_email == username || users.username == username));

            if (auth_user == null)
            {
                ModelState.AddModelError("", "Invalid username or email.");
                return View(new User());
            }

            bool vaildPass = BCrypt.Net.BCrypt.Verify(password, auth_user.password);

            if (!vaildPass)
            {
                ModelState.AddModelError("", "Invalid password.");
                return View(new User());
            }

            if (!auth_user.user_role.Equals(role, StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError("", "Invalid role selected.");
                return View(new User());
            }


            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, auth_user.username),
                new Claim(ClaimTypes.Email, auth_user.user_email),
                new Claim(ClaimTypes.Role, auth_user.user_role),
                new Claim("UserId", auth_user.Id.ToString())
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

            if (auth_user.user_role == "Admin")
            {
                return RedirectToAction("Dashboard", "Admin");
            }
            else if (auth_user.user_role == "Staff")
            {
                return RedirectToAction("Index", "Staff");
            }

            return RedirectToAction("Login", "Login");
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



