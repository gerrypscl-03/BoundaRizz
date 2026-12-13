using System.Net;
using System.Net.Mail;

namespace BoundaRizz.Web.Services;

/// <summary>Sends mail through a Gmail account using an app password (see README note in appsettings: Email section).</summary>
public class EmailSender(IConfiguration config)
{
    private string Address => config["Email:Address"]?.Trim() ?? "";
    private string AppPassword => (config["Email:AppPassword"] ?? "").Replace(" ", "");

    public bool IsConfigured => Address.Length > 0 && AppPassword.Length > 0;

    public async Task SendResetCodeAsync(string to, string code)
    {
        var html = $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;max-width:420px;margin:auto;border:1px solid #e6e7ee;border-top:5px solid #f5b301;border-radius:12px;overflow:hidden">
              <div style="background:#060a30;color:#fff;padding:16px 20px;font-size:18px;font-weight:600">BoundaRizz</div>
              <div style="padding:20px;color:#1b1f3b">
                <p style="margin:0 0 12px">Use this code to reset your password:</p>
                <p style="margin:0 0 16px;font-size:32px;letter-spacing:8px;font-weight:700;color:#060a30">{code}</p>
                <p style="margin:0;color:#6b6f85;font-size:13px">It only works for a few minutes. If you didn't ask for it, you can ignore this email and your password stays the same.</p>
              </div>
            </div>
            """;
        await SendAsync(to, "Your BoundaRizz password reset code", html);
    }

    private async Task SendAsync(string to, string subject, string html)
    {
        using var client = new SmtpClient("smtp.gmail.com", 587)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(Address, AppPassword)
        };
        using var message = new MailMessage(new MailAddress(Address, "BoundaRizz"), new MailAddress(to))
        {
            Subject = subject,
            Body = html,
            IsBodyHtml = true
        };
        await client.SendMailAsync(message);
    }
}
