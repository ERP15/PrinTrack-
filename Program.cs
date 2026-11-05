using System.Threading.RateLimiting;
using System.Diagnostics;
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
builder.Services.AddScoped<IMFAService, MFAServices>();
builder.Services.AddScoped<IDatabaseBackupService, DatabaseBackupService>();
builder.Services.AddHttpClient<DatabaseBackupService>();
builder.Services.AddMemoryCache();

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
    });

builder.Services.AddAuthorization();

// HTTP client registration (limit timeout kept)
builder.Services.AddHttpClient("ForecastAPI", c =>
{
    var baseUrl = builder.Configuration["ForecastApi:BaseUrl"] ?? "https://localhost:5000/";
    c.BaseAddress = new Uri(baseUrl);
    c.Timeout = TimeSpan.FromSeconds(30);
});

// Antiforgery is used via [ValidateAntiForgeryToken] on POSTs — keep using it.
// Optionally register a global antiforgery policy here.

var app = builder.Build();
var pythonExcutable = GetPythonExecutable();

var pythonAPIPath = Path.Combine(AppContext.BaseDirectory,"..","..","..","PythonAPI","app.py");

var pythonProcess = new Process
{
    StartInfo = new ProcessStartInfo
    {
        FileName = pythonExcutable,
        Arguments = $"\"{pythonAPIPath}\"",
        WorkingDirectory = Path.GetDirectoryName(pythonAPIPath),
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    }

};

try
{
    if (File.Exists(pythonAPIPath))
    { 
        pythonProcess.OutputDataReceived += (sender, args) =>
        { 
            if (!string.IsNullOrEmpty(args.Data))
            {
                Console.WriteLine($"[PythonAPI] {args.Data}");
            }
        
        };
    
        pythonProcess.ErrorDataReceived += (sender, args) =>
        {
            if (!string.IsNullOrEmpty(args.Data))
            {
                Console.WriteLine($"[PythonAPI][Error] {args.Data}");
            }
        };

        pythonProcess.Start();
        pythonProcess.BeginOutputReadLine();
        pythonProcess.BeginErrorReadLine();
        Console.WriteLine("ForecastAPI started successfully.");

        var appLifeTime = app.Services.GetRequiredService<IHostApplicationLifetime>();
        appLifeTime.ApplicationStopping.Register(() =>
        {
            try
            {
                if (!pythonProcess.HasExited)
                {
                    pythonProcess.Kill();
                    pythonProcess.WaitForExit(5000);
                    Console.WriteLine("PythonAPI process terminated.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error terminating PythonAPI process: {ex.Message}");
            }
            finally
            {
                pythonProcess.Dispose();
            }

        });


    }
    else
    {
        Console.WriteLine($"PythonAPI script not found at {pythonAPIPath}. Please ensure the path is correct.");
    }
}

catch (Exception ex)
{  
    Console.WriteLine($"Failed to start PythonAPI: {ex.Message}");
}


// ---------- Middleware pipeline ----------

// Forwarded headers if behind a proxy/load balancer
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

// Production-only hardening
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(exceptionHandlerApp =>
    {
        exceptionHandlerApp.Run(async context =>
        {
            context.Response.ContentType = "text/html";
            var exceptionHandlerPathFeature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>();
            var statusCode = context.Response.StatusCode;

            // Redirect to error page with status code
            context.Response.Redirect($"/Home/Error?statusCode={statusCode}");
            await Task.CompletedTask;
        });
    });

    app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");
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

try
{
    app.Run();
}
finally
{
    try { 
        if (!pythonProcess.HasExited)
        {
            pythonProcess.Kill();
            pythonProcess.WaitForExit();
            Console.WriteLine("PythonAPI process terminated.");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error terminating PythonAPI process: {ex.Message}");
    }

    pythonProcess.Dispose();

}

static string GetPythonExecutable()
{
    // Try environment variable first
    var pythonPath = Environment.GetEnvironmentVariable("PYTHON_PATH");
    if (!string.IsNullOrEmpty(pythonPath) && File.Exists(pythonPath))
    {
        return pythonPath;
    }

    // Try common installation paths
    string[] commonPaths = new[]
    {
        "python",  // System PATH
        "python3",  // System PATH
        Environment.ExpandEnvironmentVariables(@"%APPDATA%\Python\Python312\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\Python312\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\Python312\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\Python\Python312\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\Python\Python313\python.exe"), // Python 3.13
        Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\Python313\python.exe"),
        Environment.ExpandEnvironmentVariables(@"%APPDATA%\Python\Python313\python.exe"),

    };

    foreach (var path in commonPaths)
    {
        try
        {
            if (File.Exists(path))
            {
                Console.WriteLine($"Found Python at: {path}");
                return path;
            }
        }
        catch
        {
            // Continue to next path
        }
    }

    Console.WriteLine("Python not found in common locations, using 'python' from PATH");
    return "python";
}