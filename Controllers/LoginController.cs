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
        private readonly ILogger<LoginController> _logger;
        private readonly IMFAService _mfaService;
        private readonly SessionActivityService _sessionActivity;

        private static readonly MemoryCacheEntryOptions _failedAttemptOptions = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15)
        };

        public LoginController(ApplicationDBContext context, IEmailServices emailServices, IMemoryCache memoryCache, IMFAService mfaService, ILogger<LoginController> logger, SessionActivityService sessionActivity)
        {
            _context = context;
            _emailService = emailServices;
            _memoryCache = memoryCache;
            _mfaService = mfaService;
            _logger = logger;
            _sessionActivity = sessionActivity;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login(bool expired = false)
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

            ViewBag.SessionExpired = expired;
            return View(new User());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ModelState.AddModelError(string.Empty, "Incorrect username or password.");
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
                
                ModelState.AddModelError("", "Incorrect username or password.");
                _memoryCache.Set(attemptKey, attempts + 1, _failedAttemptOptions);
                return View(new User());
            }

            // Clear failed attempts on successful login
            _memoryCache.Remove(attemptKey);

            if (auth_user.IsMFARequired)
            {
                await _mfaService.GenerateAndSendMFACodeAsync(auth_user.Id, auth_user.user_email);

                _memoryCache.Set($"mfa-pending:{auth_user.Id}", new {auth_user.Id, auth_user.username, auth_user.user_email},
                    new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)});

                var mfaViewModel = new MFAVerificationViewModel
                {
                    UserId = auth_user.Id,
                    Username = auth_user.username,
                    MaskEmail = MaskEmail(auth_user.user_email),
                    MFAType = "Email",

                };

                return RedirectToAction("VerifyMFA", new {userId = auth_user.Id });
            }
          
            await SignInUser(auth_user);
            await RecordLoginAuditAsync(auth_user);

            if (auth_user.MustChangePassword)
            {
                return RedirectToAction(nameof(ChangePassword));
            }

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


        //GET: /Login/VerifyMFA
        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> VerifyMFA(int userId)
        {
            var pendingAuth = _memoryCache.Get($"mfa-pending:{userId}");
            if (pendingAuth == null)
            { 
                return RedirectToAction("Login", "Login");
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null)
            {
                return RedirectToAction("Login", "Login");
            }

            var mfaViewModel = new MFAVerificationViewModel
            {
                UserId = user.Id,
                Username = user.username,
                MaskEmail = MaskEmail(user.user_email),
                MFAType = "Email",
            };
            return View(mfaViewModel);
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> ResendMFACode(int userId)
        {
            var pendingAuth = _memoryCache.Get($"mfa-pending:{userId}");
            if (pendingAuth == null)
            {
                return RedirectToAction("Login", "Login");
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null)
            {
                return RedirectToAction("Login", "Login");
            }

            await _mfaService.GenerateAndSendMFACodeAsync(user.Id, user.user_email);

            _memoryCache.Set($"mfa-pending:{user.Id}", new { user.Id, user.username, user.user_email },
                new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10) });

            return RedirectToAction("VerifyMFA", new { userId = user.Id });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyMFA(MFAVerificationViewModel model)
        {
            var pendngAuth = _memoryCache.Get($"mfa-pending:{model.UserId}");
            if (pendngAuth == null)
            {
                ModelState.AddModelError("", "Session expired. Please log in again.");
                return RedirectToAction("Login", "Login");
            }

            if (string.IsNullOrWhiteSpace(model.VerificationCode))
            {
                ModelState.AddModelError("", "Please enter the verification code.");
                return View(model);
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == model.UserId);
            if (user == null)
            {
                ModelState.AddModelError("", "User not found.");
                return RedirectToAction("Login", "Login");
            }

            var isValid = await _mfaService.VerifyMFACodeAsync(model.UserId, model.VerificationCode);

            if (!isValid)
            {
                ModelState.AddModelError("VerificationCode", "Invalid or expired verification code.");
                model.MaskEmail = MaskEmail(user.user_email);
                return View(model);
            }

            _memoryCache.Remove($"mfa-pending:{model.UserId}");

            await SignInUser(user);
            await RecordLoginAuditAsync(user);
            if (user.MustChangePassword)
            {
                return RedirectToAction(nameof(ChangePassword));
            }

            if (user.user_role == "Admin")
            {
                return RedirectToAction("Dashboard", "Admin");
            }
            else if (user.user_role == "Staff")
            {
                return RedirectToAction("Sales", "Staff");
            }
            
            return RedirectToAction("Login", "Login");
        }

        private async Task SignInUser(User user)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.username),
                new Claim(ClaimTypes.Email, user.user_email),
                new Claim(ClaimTypes.Role, user.user_role),
                new Claim("UserId", user.Id.ToString()),
                new Claim("MustChangePassword", user.MustChangePassword.ToString()),
                new Claim("SessionId", _sessionActivity.StartSession())
            };
            var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var authProperties = new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(SessionActivityService.TimeoutSeconds)
            };
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(claimsIdentity), authProperties);
        }

        private async Task RecordLoginAuditAsync(User user)
        {
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = user.Id,
                Action = "Successful login.",
                DateTime = DateTime.Now
            });
            await _context.SaveChangesAsync();
        }

        [Authorize]
        [HttpGet]
        public IActionResult ChangePassword()
        {
            return View(new ChangePasswordViewModel());
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var userIdClaim = User.FindFirst("UserId");
            if (userIdClaim == null || !int.TryParse(userIdClaim.Value, out var userId))
            {
                return RedirectToAction(nameof(Login));
            }

            var user = await _context.Users.FindAsync(userId);
            if (user == null)
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return RedirectToAction(nameof(Login));
            }

            if (!BCrypt.Net.BCrypt.Verify(model.CurrentPassword, user.password))
            {
                ModelState.AddModelError(nameof(model.CurrentPassword), "Current password is incorrect.");
                return View(model);
            }

            user.password = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
            user.MustChangePassword = false;
            await _context.SaveChangesAsync();
            await SignInUser(user);

            if (user.user_role == "Admin")
            {
                return RedirectToAction("Dashboard", "Admin");
            }

            return RedirectToAction("Sales", "Staff");
        }

        private string MaskEmail(string email)
        {
           if(string.IsNullOrEmpty(email))
                return string.Empty;

           var parts = email.Split('@');
            if (parts.Length != 2)
                return email;

           var localPart = parts[0];
           var domainPart = parts[1];
           
           if (localPart.Length <= 2)
                return $"{localPart[0]}***@{domainPart}";
           var visibleChars = localPart.Substring(0, 2);
           var maskedPart = new string('*', localPart.Length - 2);
           return $"{visibleChars}{maskedPart}@{domainPart}";
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            _sessionActivity.Remove(User.FindFirst("SessionId")?.Value);
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login", "Login");
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Activity()
        {
            return Ok();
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
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send password reset email to {Email}", user.user_email);
                // Optionally, return error to user in development
                if (!User.Identity?.IsAuthenticated == true)
                {
                    ModelState.AddModelError("", "Failed to send reset email. Please contact support.");
                    return View();
                }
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
