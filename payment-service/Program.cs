var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { service = "payment", status = "ok" }));

// Имитация внешней платёжной системы: карта "0000" отклоняется, любая другая одобряется
app.MapPost("/pay", (PayRequest req, ILogger<Program> log) =>
{
    if (req.Amount <= 0) return Results.BadRequest(new { error = "amount должен быть больше 0" });

    if (req.Card == "0000")
    {
        log.LogWarning("Payment: платёж по брони {Id} на {Amount} отклонён банком", req.BookingId, req.Amount);
        return Results.Ok(new PayResult(false, null, "карта отклонена банком"));
    }

    var tx = Guid.NewGuid().ToString("N");
    log.LogInformation("Payment: платёж {Tx} по брони {Id} на {Amount} одобрен", tx, req.BookingId, req.Amount);
    return Results.Ok(new PayResult(true, tx, null));
});

app.Run();

public record PayRequest(int BookingId, decimal Amount, string? Card);
public record PayResult(bool Approved, string? TransactionId, string? Reason);
