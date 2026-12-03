using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Modules.Payments.Persistence;

namespace TuCuota.Api.Payments;

public enum WebhookIngestResult { Accepted, Duplicate, InvalidSignature, Malformed }

/// <summary>
/// R6.2 — Recepción de notificaciones de la pasarela. Es la única ruta pública sin sesión del dominio financiero: verifica la firma,
/// guarda el evento en el inbox y responde enseguida. Nunca cambia estados por el contenido del webhook: el procesador consulta a la
/// pasarela (SPEC-019, ADR-0011).
/// </summary>
public static class GatewayWebhookEndpoints
{
    public const string RateLimitPolicy = "gateway-webhooks";
    private const int MaxBodyBytes = 16 * 1024;

    public static void MapGatewayWebhookEndpoints(this WebApplication app)
    {
        app.MapPost("/api/payments/webhooks/{provider}", ReceiveAsync).AllowAnonymous().DisableAntiforgery().RequireRateLimiting(RateLimitPolicy)
            .WithName("ReceiveGatewayNotification").Produces(200).Produces(400).Produces(401).Produces(404).Produces(413).Produces(503);
    }

    private static async Task<IResult> ReceiveAsync(string provider, HttpContext context, PaymentsDbContext payments, TimeProvider clock,
        IOptions<OnlineCheckoutOptions> options, ILoggerFactory loggers, CancellationToken ct)
    {
        var gateway = context.RequestServices.GetService<IPaymentGateway>();
        if (gateway is null || !string.Equals(provider, gateway.Provider, StringComparison.OrdinalIgnoreCase)) return Results.NotFound();
        var secret = WebhookSecret(gateway, options.Value);
        if (secret is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (context.Request.ContentLength > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        JsonElement body;
        try { body = await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.Body, cancellationToken: ct); }
        catch (JsonException) { return Results.BadRequest(new { code = "malformed_notification" }); }
        var notification = Parse(body, context.Request.Query["data.id"].ToString(), context.Request.Headers["x-request-id"].ToString(),
            context.Request.Headers["x-signature"].ToString());
        var result = notification is null ? WebhookIngestResult.Malformed : await IngestAsync(gateway.Provider, notification, secret, payments, clock, ct);
        if (result == WebhookIngestResult.InvalidSignature)
            LogRejected(loggers.CreateLogger(typeof(GatewayWebhookEndpoints).FullName!), gateway.Provider, context.Connection.RemoteIpAddress?.ToString());
        return result switch
        {
            WebhookIngestResult.Accepted or WebhookIngestResult.Duplicate => Results.Ok(),
            WebhookIngestResult.InvalidSignature => Results.Unauthorized(),
            _ => Results.BadRequest(new { code = "malformed_notification" }),
        };
    }

    public static string? WebhookSecret(IPaymentGateway gateway, OnlineCheckoutOptions options) =>
        !string.IsNullOrEmpty(options.WebhookSecret) ? options.WebhookSecret : (gateway as SimulatedPaymentGateway)?.WebhookSecret;

    /// <summary>Verifica la firma y guarda el evento una sola vez por proveedor y clave. Los reenvíos responden igual que el original.</summary>
    public static async Task<WebhookIngestResult> IngestAsync(string provider, GatewayNotification notification, string secret, PaymentsDbContext payments,
        TimeProvider clock, CancellationToken ct)
    {
        if (!WebhookSignature.Verify(secret, notification.Signature, notification.RequestId, notification.DataId)) return WebhookIngestResult.InvalidSignature;
        var key = $"{notification.Type}:{notification.DataId}:{(string.IsNullOrEmpty(notification.NotificationId) ? notification.RequestId : notification.NotificationId)}";
        if (key.Length > 200) return WebhookIngestResult.Malformed;
        var now = clock.GetUtcNow();
        payments.Inbox.Add(new GatewayInboxEvent
        {
            Id = Guid.NewGuid(), Provider = provider, EventKey = key, Type = notification.Type, Action = notification.Action, ResourceId = notification.DataId,
            ReceivedAt = now, Status = InboxStatuses.Received, NextAttemptAt = now,
        });
        try
        {
            await payments.SaveChangesAsync(ct);
            return WebhookIngestResult.Accepted;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            payments.ChangeTracker.Clear();
            return WebhookIngestResult.Duplicate;
        }
    }

    private static GatewayNotification? Parse(JsonElement body, string queryDataId, string requestId, string signature)
    {
        if (body.ValueKind != JsonValueKind.Object) return null;
        var type = Text(body, "type") ?? Text(body, "topic");
        var action = Text(body, "action") ?? string.Empty;
        var bodyDataId = body.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object ? Text(data, "id") : null;
        var dataId = string.IsNullOrWhiteSpace(queryDataId) ? bodyDataId : queryDataId;
        if (string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(dataId) || dataId.Length > 200 || type.Length > 100 || action.Length > 100) return null;
        // La firma cubre el data.id de la consulta; uno distinto en el cuerpo es una notificación adulterada.
        if (bodyDataId is not null && !string.Equals(bodyDataId, dataId, StringComparison.Ordinal)) return null;
        return new GatewayNotification(Text(body, "id") ?? string.Empty, type, action, dataId, requestId, signature);
    }

    private static string? Text(JsonElement element, string name) => element.TryGetProperty(name, out var value) ? value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetRawText(),
        _ => null,
    } : null;

    private static void LogRejected(ILogger logger, string provider, string? remote) => RejectedMessage(logger, provider, remote, null);

    private static readonly Action<ILogger, string, string?, Exception?> RejectedMessage =
        LoggerMessage.Define<string, string?>(LogLevel.Warning, new EventId(6201, "GatewayWebhookRejected"),
            "Rejected {Provider} notification with an invalid signature from {RemoteAddress}.");
}
