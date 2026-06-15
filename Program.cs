using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using PrintTrack.Data;
using Rotativa.AspNetCore;
using PrintTrack.Services;

var builder = WebApplication.CreateBuilder(args);

//Services
builder.Services.AddControllersWithViews();

// HSTS (configured for production)
builder.Services.AddHsts(options =>
{
    options.Preload = true;
    options.IncludeSubDomains = true;
    options.MaxAge = TimeSpan.FromDays(365);
});

// Rate limiting (global and per-IP)
builder.Services.AddRateLimiter(options =>
{
    // Per-IP fixed window limiter (auth endpoints will be throttled via same global limiter)
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "anon",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,                 
                Window = TimeSpan.FromMinutes(1), 
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
    options.OnRejected = (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        return new ValueTask();
    };
});

// Database
builder.Services.AddDbContext<ApplicationDBContext>(options =>
    options.UseMySql(builder.Configuration.GetConnectionString("DefaultConnection"),
        new MySqlServerVersion(new Version(8, 0, 21))));

// DI
builder.Services.AddScoped<IEmailServices, EmailServices>();

// Authentication (cookie)
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Login/Login";
        options.AccessDeniedPath = "/Login/Login";
        options.Cookie.Name = "PrintTrack.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict; // stricter
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
        // Consider: options.TicketDataFormat = ... for custom data protection store
    });

builder.Services.AddAuthorization();

// HTTP client registration (limit timeout kept)
builder.Services.AddHttpClient("ForecastApi", c =>
{
    var baseUrl = builder.Configuration["ForecastApi:BaseUrl"] ?? "https://localhost:5001/";
    c.BaseAddress = new Uri(baseUrl);
    c.Timeout = TimeSpan.FromSeconds(30);
});

// Antiforgery is used via [ValidateAntiForgeryToken] on POSTs — keep using it.
// Optionally register a global antiforgery policy here.

var app = builder.Build();

// ---------- Middleware pipeline ----------

// Forwarded headers if behind a proxy/load balancer
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

// Production-only hardening
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Serve static files
app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// Apply rate limiting early
app.UseRateLimiter();

// Security headers middleware (CSP example, tune for your app)
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "geolocation=(), microphone=()";
    // HSTS is applied via UseHsts in production above
    await next();
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Login}/{action=Login}/{id?}");

RotativaConfiguration.Setup(app.Environment.WebRootPath, "Rotativa");

app.Run();