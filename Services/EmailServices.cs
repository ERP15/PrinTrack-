using System.Net.Mail;

namespace PrintTrack.Services
{
    public class EmailServices : IEmailServices
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailServices> _logger;

        public EmailServices(IConfiguration configuration, ILogger<EmailServices> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task SendEmailAsync(string recipientEmail, string subject, string body)
        {
            try
            {
                var fromEmail = _configuration["EmailSettings:From"];
                var smtpServer = _configuration["EmailSettings:SmtpServer"];
                var portStr = _configuration["EmailSettings:Port"];
                var username = _configuration["EmailSettings:Username"];
                var password = _configuration["EmailSettings:Password"];

                // Validate configuration
                if (string.IsNullOrWhiteSpace(fromEmail) || string.IsNullOrWhiteSpace(smtpServer) ||
                    string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                {
                    _logger.LogError("EmailSettings configuration is missing or incomplete. Check appsettings.json EmailSettings section.");
                    throw new InvalidOperationException("Email configuration is not properly set up. Please configure EmailSettings in appsettings.json");
                }

                if (!int.TryParse(portStr, out int port))
                {
                    _logger.LogError("EmailSettings:Port is not a valid integer. Current value: {Port}", portStr);
                    throw new InvalidOperationException("SMTP port configuration is invalid.");
                }

                var message = new MailMessage(fromEmail, recipientEmail, subject, body)
                {
                    IsBodyHtml = true
                };

                using var client = new SmtpClient(smtpServer, port)
                {
                    Credentials = new System.Net.NetworkCredential(username, password),
                    EnableSsl = true,
                    Timeout = 10000 // 10 second timeout
                };

                await client.SendMailAsync(message);
                _logger.LogInformation("Email sent successfully to {RecipientEmail}", recipientEmail);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send email to {RecipientEmail}. Error: {ErrorMessage}",
                    recipientEmail, ex.Message);
                throw; // Re-throw so the caller knows it failed
            }
        }
    }
}
