using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace FFM.Workforce.Api.Services
{
    public interface IEmailSender
    {
        Task<(bool Delivered, string? Error)> SendMfaCodeEmailAsync(string email, string verificationCode);
        Task SendPasswordResetEmailAsync(string email, string resetToken);
        Task<(bool Delivered, string? Error)> SendEmailAsync(string recipient, string subject, string htmlBody, string? fallbackLogToken = null);
    }

    public class EmailSender : IEmailSender
    {
        private readonly ILogger<EmailSender> _logger;
        private readonly IConfiguration _config;

        public EmailSender(ILogger<EmailSender> logger, IConfiguration config)
        {
            _logger = logger;
            _config = config;
        }

        public async Task<(bool Delivered, string? Error)> SendMfaCodeEmailAsync(string email, string verificationCode)
        {
            var htmlBody = $@"
<!DOCTYPE html>
<html>
<head>
    <meta charset='utf-8'>
    <title>Your 2FA Verification Code</title>
</head>
<body style='font-family: -apple-system, BlinkMacSystemFont, ""Segoe UI"", Roboto, Helvetica, Arial, sans-serif; background-color: #f3f7f7; margin: 0; padding: 24px; color: #1a2b2c;'>
    <div style='max-width: 520px; margin: 0 auto; background: #ffffff; border-radius: 16px; border: 1px solid #d8e4e5; overflow: hidden; box-shadow: 0 4px 12px rgba(0,0,0,0.05);'>
        <div style='background-color: #1C585C; padding: 24px; text-align: center; color: white;'>
            <h2 style='margin: 0; font-size: 20px; font-weight: 700;'>Muscat Municipality</h2>
            <p style='margin: 4px 0 0; font-size: 12px; color: #a3d9d2; letter-spacing: 1px; text-transform: uppercase;'>Two-Step Verification (2FA)</p>
        </div>
        <div style='padding: 32px 24px; text-align: center;'>
            <h3 style='margin-top: 0; color: #1a2b2c; font-size: 18px;'>Login Verification Code</h3>
            <p style='font-size: 14px; line-height: 1.6; color: #5a7174;'>
                Use the 6-digit verification code below to complete your sign-in to the Muscat Municipality Field Force Portal.
            </p>
            <div style='margin: 24px auto; padding: 18px 24px; background-color: #E6F4F1; border-radius: 14px; border: 2px solid #1C585C; max-width: 240px;'>
                <span style='font-family: monospace; font-size: 32px; font-weight: 800; letter-spacing: 8px; color: #1C585C;'>{verificationCode}</span>
            </div>
            <p style='font-size: 12px; color: #8fa6a8; margin-top: 20px;'>
                This code expires in <strong>5 minutes</strong>. Do not share this code with anyone.
            </p>
        </div>
    </div>
</body>
</html>";

            return await SendEmailAsync(email, $"Your 2FA Verification Code: {verificationCode}", htmlBody, verificationCode);
        }

        public async Task SendPasswordResetEmailAsync(string email, string resetToken)
        {
            var portalBase = _config["Portal:BaseUrl"] ?? "https://ffm-portal.netlify.app";
            var resetUrl = $"{portalBase.TrimEnd('/')}/?token={resetToken}";
            var htmlBody = $@"
<!DOCTYPE html>
<html>
<head><meta charset='utf-8'><title>Password Reset Request</title></head>
<body style='font-family: -apple-system, BlinkMacSystemFont, ""Segoe UI"", Roboto, Helvetica, Arial, sans-serif; background-color: #f3f7f7; margin: 0; padding: 24px; color: #1a2b2c;'>
    <div style='max-width: 560px; margin: 0 auto; background: #ffffff; border-radius: 16px; border: 1px solid #d8e4e5; overflow: hidden;'>
        <div style='background-color: #1C585C; padding: 24px; text-align: center; color: white;'>
            <h2 style='margin: 0; font-size: 20px; font-weight: 700;'>Muscat Municipality</h2>
            <p style='margin: 4px 0 0; font-size: 12px; color: #a3d9d2; text-transform: uppercase;'>Field Force Management Portal</p>
        </div>
        <div style='padding: 32px 24px;'>
            <h3 style='margin-top: 0; color: #1a2b2c; font-size: 18px;'>Password Recovery Request</h3>
            <p style='font-size: 14px; line-height: 1.6; color: #5a7174;'>
                We received a password reset request for <strong>{email}</strong>.
            </p>
            <div style='text-align: center; margin: 28px 0;'>
                <a href='{resetUrl}' style='display: inline-block; background-color: #1C585C; color: #ffffff; padding: 12px 28px; font-size: 14px; font-weight: 600; text-decoration: none; border-radius: 10px;'>
                    Reset My Password
                </a>
            </div>
        </div>
    </div>
</body>
</html>";

            await SendEmailAsync(email, "Password Reset Request - Muscat Municipality FFM", htmlBody, resetToken);
        }

        private static (string Host, int Port, bool EnableSsl) ResolveSmtpEndpoint(IConfiguration config, string? username)
        {
            var configuredHost = config["Smtp:Host"]?.Trim();
            var provider = config["Smtp:Provider"]?.Trim().ToLowerInvariant();
            var port = int.TryParse(config["Smtp:Port"], out var parsedPort) && parsedPort > 0 ? parsedPort : 587;
            var enableSsl = !bool.TryParse(config["Smtp:EnableSsl"], out var parsedSsl) || parsedSsl;

            if (!string.IsNullOrWhiteSpace(configuredHost))
            {
                return (configuredHost, port, enableSsl);
            }

            // Auto-detect common providers when Smtp:Host is omitted
            var domain = string.Empty;
            if (!string.IsNullOrWhiteSpace(username) && username.Contains('@'))
            {
                domain = username.Split('@')[1].Trim().ToLowerInvariant();
            }

            if (provider == "gmail" || domain == "gmail.com" || domain == "googlemail.com")
                return ("smtp.gmail.com", port, true);
            if (provider == "outlook" || provider == "office365" || domain is "outlook.com" or "hotmail.com" or "live.com" or "office365.com")
                return ("smtp.office365.com", port, true);
            if (provider == "yahoo" || domain is "yahoo.com" or "ymail.com")
                return ("smtp.mail.yahoo.com", port, true);
            if (provider == "zoho" || domain == "zoho.com")
                return ("smtp.zoho.com", port, true);
            if (provider == "sendgrid")
                return ("smtp.sendgrid.net", port, true);

            return (string.Empty, port, enableSsl);
        }

        public async Task<(bool Delivered, string? Error)> SendEmailAsync(string recipient, string subject, string htmlBody, string? fallbackLogToken = null)
        {
            if (string.IsNullOrWhiteSpace(recipient) || !recipient.Contains('@'))
            {
                _logger.LogWarning("[SMTP SKIPPED] Recipient '{Recipient}' is not a valid email address.", recipient);
                return (false, "Invalid recipient email address.");
            }

            var username = _config["Smtp:Username"]?.Trim();
            var password = _config["Smtp:Password"];
            var (host, port, enableSsl) = ResolveSmtpEndpoint(_config, username);

            var configuredFrom = _config["Smtp:SenderEmail"]?.Trim();
            var senderEmail = !string.IsNullOrWhiteSpace(configuredFrom)
                ? configuredFrom
                : (!string.IsNullOrWhiteSpace(username) && username.Contains('@') ? username : "no-reply@muscat.gov.om");
            var senderName = _config["Smtp:SenderName"]?.Trim() ?? "Muscat Municipality FFM";
            var timeoutMs = int.TryParse(_config["Smtp:TimeoutMs"], out var t) && t > 0 ? t : 15000;

            var brevoApiKey = _config["Brevo:ApiKey"]?.Trim();
            if (!string.IsNullOrWhiteSpace(brevoApiKey))
            {
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(timeoutMs) };
                    http.DefaultRequestHeaders.Add("api-key", brevoApiKey);
                    var payload = JsonSerializer.Serialize(new
                    {
                        sender = new { name = senderName, email = senderEmail },
                        to = new[] { new { email = recipient } },
                        subject,
                        htmlContent = htmlBody
                    });
                    using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                    var resp = await http.PostAsync("https://api.brevo.com/v3/smtp/email", content);
                    if (resp.IsSuccessStatusCode)
                    {
                        _logger.LogInformation("[BREVO SENT] To={Recipient} Subject={Subject}", recipient, subject);
                        return (true, null);
                    }
                    var errBody = await resp.Content.ReadAsStringAsync();
                    _logger.LogWarning("[BREVO FAILED] Status={Status} Body={Body}", resp.StatusCode, errBody);
                    return (false, $"Brevo error ({resp.StatusCode}): {errBody}");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[BREVO ERROR] Failed to send email to {Recipient}", recipient);
                    return (false, ex.Message);
                }
            }

            var resendApiKey = _config["Resend:ApiKey"]?.Trim();
            if (!string.IsNullOrWhiteSpace(resendApiKey))
            {
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(timeoutMs) };
                    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", resendApiKey);
                    var fromAddress = _config["Resend:FromEmail"]?.Trim() ?? "onboarding@resend.dev";
                    var payload = JsonSerializer.Serialize(new
                    {
                        from = $"{senderName} <{fromAddress}>",
                        to = new[] { recipient },
                        subject,
                        html = htmlBody
                    });
                    using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                    var resp = await http.PostAsync("https://api.resend.com/emails", content);
                    if (resp.IsSuccessStatusCode)
                    {
                        _logger.LogInformation("[RESEND SENT] To={Recipient} Subject={Subject}", recipient, subject);
                        return (true, null);
                    }
                    var errBody = await resp.Content.ReadAsStringAsync();
                    _logger.LogWarning("[RESEND FAILED] Status={Status} Body={Body}", resp.StatusCode, errBody);
                    return (false, $"Resend error ({resp.StatusCode}): {errBody}");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[RESEND ERROR] Failed to send email to {Recipient}", recipient);
                    return (false, ex.Message);
                }
            }

            if (!string.IsNullOrWhiteSpace(host) && !string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password))
            {
                try
                {
                    using var message = new MailMessage
                    {
                        From = new MailAddress(senderEmail, senderName),
                        Subject = subject,
                        Body = htmlBody,
                        IsBodyHtml = true
                    };
                    message.To.Add(new MailAddress(recipient.Trim()));

                    using var client = new SmtpClient(host, port)
                    {
                        DeliveryMethod = SmtpDeliveryMethod.Network,
                        UseDefaultCredentials = false,
                        Credentials = new NetworkCredential(username, password),
                        EnableSsl = enableSsl,
                        Timeout = timeoutMs
                    };

                    await client.SendMailAsync(message);
                    _logger.LogInformation(
                        "[SMTP DISPATCH SUCCESS] Email delivered to {Recipient} via {Host}:{Port}. Subject: '{Subject}'.",
                        recipient, host, port, subject);
                    return (true, null);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "[SMTP DISPATCH FAILED] Could not deliver email to {Recipient} via {Host}:{Port}.",
                        recipient, host, port);
                    return (false, ex.Message);
                }
            }

            _logger.LogInformation(
                "[EMAIL DEV FALLBACK] SMTP credentials not configured. Destination: {Recipient} | Subject: '{Subject}' | Code: {Code}",
                recipient, subject, fallbackLogToken ?? "(none)");
            return (false, "SMTP credentials not configured.");
        }
    }
}
