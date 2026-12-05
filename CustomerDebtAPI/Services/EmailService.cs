using System.Net;
using System.Net.Mail;

namespace CustomerDebtAPI.Services
{
    public interface IEmailService
    {
        Task<bool> SendPasswordResetAsync(string toEmail, string username, string resetLink);
    }

    // Sends email through an SMTP account (for example Gmail).
    // Settings (keep the password OUT of the code):
    //   Email:SenderAddress  the sender email
    //   Email:Password       the app password of that email
    //   Email:Host / Email:Port / Email:SenderName are optional
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _config;
        private readonly ILogger<EmailService> _logger;

        public EmailService(IConfiguration config, ILogger<EmailService> logger)
        {
            _config = config;
            _logger = logger;
        }

        public async Task<bool> SendPasswordResetAsync(string toEmail, string username, string resetLink)
        {
            var host = _config["Email:Host"] ?? "smtp.gmail.com";
            var port = int.TryParse(_config["Email:Port"], out var parsedPort) ? parsedPort : 587;
            var senderAddress = _config["Email:SenderAddress"];
            var password = _config["Email:Password"];
            var senderName = _config["Email:SenderName"] ?? "Cleofer Store";

            if (string.IsNullOrWhiteSpace(senderAddress) || string.IsNullOrWhiteSpace(password))
            {
                _logger.LogWarning(
                    "Password reset email was NOT sent: Email:SenderAddress and Email:Password are not set.");
                return false;
            }

            var safeName = WebUtility.HtmlEncode(username);
            var safeLink = WebUtility.HtmlEncode(resetLink);

            var body =
                "<div style=\"font-family:Arial,sans-serif;max-width:480px;margin:auto;color:#0F172A\">" +
                "<h2 style=\"margin-bottom:8px\">Reset your password</h2>" +
                $"<p>Hi {safeName},</p>" +
                "<p>We received a request to reset the password of your Cleofer Store account. " +
                "Click the button below to choose a new password. " +
                "This link works only once and expires in 30 minutes.</p>" +
                $"<p style=\"margin:24px 0\"><a href=\"{safeLink}\" " +
                "style=\"background:#2563EB;color:#ffffff;padding:12px 20px;border-radius:8px;" +
                "text-decoration:none;font-weight:bold\">Reset password</a></p>" +
                "<p style=\"font-size:13px;color:#64748B\">If you did not ask for this, you can ignore this email. " +
                "Your password will stay the same.</p>" +
                "</div>";

            try
            {
                using var message = new MailMessage
                {
                    From = new MailAddress(senderAddress, senderName),
                    Subject = "Reset your Cleofer Store password",
                    Body = body,
                    IsBodyHtml = true
                };

                message.To.Add(toEmail);

                using var client = new SmtpClient(host, port)
                {
                    EnableSsl = true,
                    Credentials = new NetworkCredential(senderAddress, password)
                };

                await client.SendMailAsync(message);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send the password reset email.");
                return false;
            }
        }
    }
}
