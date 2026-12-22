using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using FoodDelivery.Service.Interfaces;

namespace FoodDelivery.Service.Implementations;

public class EmailService : IEmailService
{
    private const string DefaultFromName = "FoodDelivery Support";
    private const string DefaultSmtpHost = "smtp.gmail.com";
    private const int DefaultSmtpPort = 587;

    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<EmailService> _logger;

    public EmailService(
        IConfiguration config,
        IHttpClientFactory httpClientFactory,
        ILogger<EmailService> logger)
    {
        _config = config;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task SendOtpEmailAsync(string toEmail, string otp)
    {
        var recipient = toEmail?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(recipient))
            throw new ArgumentException("Địa chỉ email người nhận không hợp lệ.", nameof(toEmail));

        var subject = "Mã OTP khôi phục mật khẩu";
        var htmlBody = BuildOtpHtmlBody(otp);
        var fromName = _config["Email:FromName"]?.Trim();
        if (string.IsNullOrWhiteSpace(fromName))
            fromName = DefaultFromName;

        // 1. Ưu tiên Google Apps Script Web App (HTTPS 443 — dùng trực tiếp Gmail, không bị Render Free chặn cổng SMTP)
        var appsScriptUrl = _config["Email:AppsScriptUrl"]?.Trim();
        if (!string.IsNullOrWhiteSpace(appsScriptUrl))
        {
            var appsScriptSecret = _config["Email:AppsScriptSecret"]?.Trim() ?? string.Empty;
            await SendViaAppsScriptAsync(appsScriptUrl, appsScriptSecret, fromName, recipient, subject, htmlBody);
            return;
        }

        // 2. Fallback SMTP (dành cho local hoặc server không chặn outbound SMTP)
        await SendViaSmtpAsync(recipient, subject, htmlBody, fromName);
    }

    private async Task SendViaAppsScriptAsync(
        string scriptUrl,
        string secret,
        string fromName,
        string toEmail,
        string subject,
        string htmlBody)
    {
        var payload = new
        {
            secret,
            to = toEmail,
            subject,
            htmlBody,
            fromName
        };

        var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(25);

        using var request = new HttpRequestMessage(HttpMethod.Post, scriptUrl);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError(
                "Apps Script email relay failed ({StatusCode}) for {Email}: {Body}",
                (int)response.StatusCode,
                toEmail,
                body);
            throw new InvalidOperationException($"Gửi email qua Google Apps Script thất bại (HTTP {(int)response.StatusCode}).");
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("ok", out var okProp) && okProp.ValueKind == JsonValueKind.True)
                return;

            var errorDetail = doc.RootElement.TryGetProperty("error", out var errProp)
                ? errProp.GetString()
                : "Phản hồi không hợp lệ.";
            _logger.LogError("Apps Script email relay returned error for {Email}: {Error}", toEmail, errorDetail);
            throw new InvalidOperationException($"Google Apps Script báo lỗi: {errorDetail}");
        }
        catch (JsonException)
        {
            _logger.LogError(
                "Apps Script returned non-JSON response (check Web App access is set to 'Anyone') for {Email}. Body prefix: {Body}",
                toEmail,
                body.Length > 200 ? body[..200] : body);
            throw new InvalidOperationException(
                "Google Apps Script không trả về JSON hợp lệ (hãy kiểm tra quyền truy cập Web App là 'Bất kỳ ai / Anyone').");
        }
    }

    private async Task SendViaSmtpAsync(string toEmail, string subject, string htmlBody, string fromName)
    {
        var senderEmail = _config["Smtp:Email"]?.Trim();
        var smtpPassword = _config["Smtp:Password"]?.Trim();
        var smtpHost = _config["Smtp:Host"]?.Trim();
        if (string.IsNullOrWhiteSpace(smtpHost))
            smtpHost = DefaultSmtpHost;

        var smtpPort = int.TryParse(_config["Smtp:Port"], out var configuredPort) && configuredPort > 0
            ? configuredPort
            : DefaultSmtpPort;

        if (string.IsNullOrWhiteSpace(senderEmail) || string.IsNullOrWhiteSpace(smtpPassword))
        {
            throw new InvalidOperationException(
                "Chưa cấu hình dịch vụ gửi email (cần Email:AppsScriptUrl hoặc Smtp:Email + Smtp:Password).");
        }

        using var smtp = new SmtpClient(smtpHost, smtpPort)
        {
            Credentials = new NetworkCredential(senderEmail, smtpPassword),
            EnableSsl = true,
            Timeout = 15000
        };

        using var mail = new MailMessage
        {
            From = new MailAddress(senderEmail, fromName),
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true
        };
        mail.To.Add(toEmail);

        try
        {
            await smtp.SendMailAsync(mail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi SMTP ({Host}:{Port}) khi gửi OTP đến {Email}", smtpHost, smtpPort, toEmail);
            throw;
        }
    }

    private static string BuildOtpHtmlBody(string otp) => $@"
        <div style='font-family: Arial, sans-serif; max-width: 520px; margin: 0 auto; border: 1px solid #e5e7eb; border-radius: 12px; padding: 24px;'>
            <h2 style='color: #111827; margin-top: 0;'>Xác nhận đặt lại mật khẩu</h2>
            <p style='color: #374151;'>Chào bạn, đây là mã OTP để khôi phục mật khẩu tài khoản EatRush / FoodDelivery của bạn:</p>
            <div style='font-size: 28px; font-weight: bold; letter-spacing: 6px; color: #ea580c; text-align: center; padding: 14px; background: #fff7ed; border-radius: 8px; margin: 18px 0;'>
                {WebUtility.HtmlEncode(otp)}
            </div>
            <p style='font-size: 13px; color: #6b7280;'>Mã OTP có hiệu lực trong <strong>10 phút</strong>. Nếu bạn không yêu cầu đặt lại mật khẩu, hãy bỏ qua email này.</p>
        </div>";
}
