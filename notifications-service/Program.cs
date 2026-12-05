using System.Collections.Concurrent;
using System.Net.Mail;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var smtpHost = Environment.GetEnvironmentVariable("SMTP_HOST") ?? "localhost";
var smtpPort = int.TryParse(Environment.GetEnvironmentVariable("SMTP_PORT"), out var p) ? p : 1025;
var mailFrom = Environment.GetEnvironmentVariable("MAIL_FROM") ?? "rental@catamarans.local";
var adminKey = Environment.GetEnvironmentVariable("ADMIN_KEY") ?? "";

var sent = new ConcurrentQueue<NotificationRecord>();

bool IsAdmin(HttpRequest r) => !string.IsNullOrEmpty(adminKey) && r.Headers["X-Admin-Key"] == adminKey;

async Task<bool> SendEmail(string to, string subject, string body)
{
    try
    {
        using var msg = new MailMessage(mailFrom, to, subject, body)
        {
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8
        };
        using var client = new SmtpClient(smtpHost, smtpPort) { EnableSsl = false, Timeout = 5000 };
        await client.SendMailAsync(msg);
        return true;
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning("Notifications: письмо на {To} не отправлено: {Message}", to, ex.Message);
        return false;
    }
}

app.MapGet("/health", () => Results.Ok(new { service = "notifications", status = "ok" }));

// Журнал уведомлений содержит почту клиентов, поэтому только для администратора
app.MapGet("/notifications", (HttpRequest http) =>
    IsAdmin(http)
        ? Results.Ok(sent.OrderByDescending(n => n.SentAt).Take(20))
        : Results.Json(new { error = "нужен ключ администратора (заголовок X-Admin-Key)" }, statusCode: 401));

app.MapPost("/notify", async (NotifyRequest req, ILogger<Program> log) =>
{
    if (string.IsNullOrWhiteSpace(req.Message))
        return Results.BadRequest(new { error = "message обязателен" });

    var emailed = false;
    if (!string.IsNullOrWhiteSpace(req.CustomerEmail))
        emailed = await SendEmail(req.CustomerEmail, $"Аренда катамаранов: бронь №{req.BookingId}", req.Message);

    sent.Enqueue(new NotificationRecord(req.BookingId, req.CustomerName, req.CustomerEmail, req.Message, emailed, DateTime.UtcNow));
    while (sent.Count > 100) sent.TryDequeue(out _);

    log.LogInformation("Notifications: клиент «{Customer}» <{Email}>, письмо отправлено: {Emailed}. {Message}",
        req.CustomerName, req.CustomerEmail, emailed, req.Message);
    return Results.Ok(new { sent = true, emailed });
});

app.Run();

public record NotifyRequest(int BookingId, string CustomerName, string? CustomerEmail, string Message);
public record NotificationRecord(int BookingId, string CustomerName, string? CustomerEmail, string Message, bool EmailSent, DateTime SentAt);
