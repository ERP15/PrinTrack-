using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Models;
using PrintTrack.Data;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using PrintTrack.Services;
using System.Web;
using Microsoft.Extensions.Caching.Memory;

namespace PrintTrack.Controllers
{
    public class LoginController : Controller
    {
        private readonly ApplicationDBContext _context;
        private readonly IEmailServices _emailService;
        private readonly IMemoryCache _memoryCache;

        private static readonly MemoryCacheEntryOptions _failedAttemptOptions = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15)
        };

        public LoginController(ApplicationDBContext context, IEmailServices emailServices, IMemoryCache memoryCache)
        {
            _context = context;
            _emailService = emailServices;
            _memoryCache = memoryCache;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Admin"))
                {
                    return RedirectToAction("Dashboard", "Admin");
                }
                else if (User.IsInRole("Staff"))
                {
                    return RedirectToAction("Sales", "Staff");
                }
            }

            return View(new User());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ModelState.AddModelError(string.Empty, "Please fill in all fields.");
                return View(new User());
            }

            var attemptKey = $"login-attempts:{username}:{HttpContext.Connection.RemoteIpAddress}";
            var attempts = _memoryCache.GetOrCreate<int>(attemptKey, e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);
                return 0;
            });
            if (attempts >= 5)
            {
                ModelState.AddModelError("", "Too many failed login attempts. Try again later.");
                return View(new User());
            }

            var auth_user = await _context.Users
                .FirstOrDefaultAsync(users => (users.user_email == username || users.username == username));

            if (auth_user == null || !BCrypt.Net.BCrypt.Verify(password, auth_user.password))
            {
                // Generic message to avoid revealing which part failed
                ModelState.AddModelError("", "Invalid username, email, role, or password.");
                _memoryCache.Set(attemptKey, attempts + 1, _failedAttemptOptions);
                return View(new User());
            }

            // Clear failed attempts on successful login
            _memoryCache.Remove(attemptKey);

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
                IsPersistent = false,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(2)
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
                return RedirectToAction("Sales", "Staff");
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

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            // Prevent authenticated users from using the Forgot Password flow
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Admin"))
                {
                    return RedirectToAction("Dashboard", "Admin");
                }
                else if (User.IsInRole("Staff"))
                {
                    return RedirectToAction("Sales", "Staff");
                }

                return RedirectToAction("Login", "Login");
            }

            return View();
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(string user_email)
        {
            // Prevent authenticated users from using the Forgot Password flow
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Admin"))
                {
                    return RedirectToAction("Dashboard", "Admin");
                }
                else if (User.IsInRole("Staff"))
                {
                    return RedirectToAction("Sales", "Staff");
                }

                return RedirectToAction("Login", "Login");
            }

            if (string.IsNullOrWhiteSpace(user_email))
            {
                ModelState.AddModelError("", "Please enter your email address.");
                return View();
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.user_email == user_email);
            if (user == null)
            {
                ViewBag.Message = "If that email exists in our system, an email with reset instructions has been sent.";
                return View();
            }

            // Replace the token generation section in ForgotPassword POST with:
            var tokenBytes = new byte[32];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                rng.GetBytes(tokenBytes);
            }
            var tokenPlain = Convert.ToBase64String(tokenBytes); // token sent by email
            // Hash token before storing
            using var sha256 = System.Security.Cryptography.SHA256.Create();
            var hashedToken = Convert.ToBase64String(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(tokenPlain)));

            user.passwordResetToken = hashedToken;
            user.passwordResetTokenExpiration = DateTime.UtcNow.AddHours(1);
            await _context.SaveChangesAsync();

            // Build callback using url-safe encoding
            var callbackURL = Url.Action("ResetPassword", "Login", new { token = tokenPlain, email = user_email }, Request.Scheme);

            var body = $@"
                <p>Hello {user.username},</p>
                <p>You requested a password reset. Click the link below to reset your password. This link expires in 1 hour.</p>
                <p><a href=""{callbackURL}"">Reset your password</a></p>
                <p>If you didn't request this, you can safely ignore this email.</p>";

            // send email (log failures)
            try
            {
                await _emailService.SendEmailAsync(user.user_email, "Password reset request", body);
            }

            catch
            {

            }

            ViewBag.Message = "If that email exists in our system, an email with reset instructions has been sent.";
            return View();

        }
        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> ResetPassword(string token, string email)
        {
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(email))
            {
                return RedirectToAction("Login");
            }

            // Hash the incoming token so it can be compared to the stored hashed token
            using var sha256 = System.Security.Cryptography.SHA256.Create();
            var hashedToken = Convert.ToBase64String(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(token)));

            var user = await _context.Users.FirstOrDefaultAsync(u => u.user_email == email && u.passwordResetToken == hashedToken);
            if (user == null || user.passwordResetTokenExpiration == null || user.passwordResetTokenExpiration < DateTime.UtcNow)
            {
                ViewBag.Message = "Invalid or expired password reset token.";
                return View("Login");
            }
            var model = new ResetPasswordViewModel
            {
                user_email = email,
                token = token
            };
            return View(model);
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);        
            }

            // In ResetPassword POST, verify incoming token by hashing and comparing:
            if (string.IsNullOrWhiteSpace(model.token) || string.IsNullOrWhiteSpace(model.user_email))
            {
                ModelState.AddModelError("", "Invalid token or email.");
                return View(model);
            }
            using var sha256Verify = System.Security.Cryptography.SHA256.Create();
            var hashedIncoming = Convert.ToBase64String(sha256Verify.ComputeHash(System.Text.Encoding.UTF8.GetBytes(model.token)));
            var user = await _context.Users.FirstOrDefaultAsync(u => u.user_email == model.user_email && u.passwordResetToken == hashedIncoming);
            if (user == null || user.passwordResetTokenExpiration == null || user.passwordResetTokenExpiration < DateTime.UtcNow)
            {
                ViewBag.Message = "Invalid or expired password reset token.";
                return View(model);
            }

            user.password = BCrypt.Net.BCrypt.HashPassword(model.password);
            user.passwordResetToken = null;
            user.passwordResetTokenExpiration = null;

            await _context.SaveChangesAsync();

            TempData["ResetSuccess"] = "Password updated. Please log in with your new password.";
            return RedirectToAction("Login");

        }

    }
}
