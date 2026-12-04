namespace TuCuota.Modules.Payments.Domain;

public static class GatewayProviders
{
    /// <summary>Simulador determinístico del puerto de pasarela, sólo para desarrollo y pruebas (R6.1).</summary>
    public const string Simulator = "Simulator";
    public const string MercadoPago = "MercadoPago";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Simulator, MercadoPago };
}

/// <summary>
/// Canal con el que el responsable paga un checkout. <see cref="Redirect"/>: página de la pasarela (Checkout Pro, tarjeta como invitado).
/// <see cref="Qr"/>: código QR dinámico de un solo uso que se paga con cualquier billetera compatible (MP, MODO, apps bancarias).
/// </summary>
public static class CheckoutChannels
{
    public const string Redirect = "Redirect";
    public const string Qr = "Qr";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Redirect, Qr };
}

/// <summary>
/// Estados de un checkout online (SPEC-004, SPEC-019). Sólo <see cref="Approved"/> cancela cuotas; ningún tiempo interno equivale a
/// cancelación del proveedor: un checkout vencido sigue <see cref="Pending"/> hasta que la pasarela confirme su resultado.
/// </summary>
public static class CheckoutStatuses
{
    /// <summary>Registrado y con cuotas protegidas; todavía no se obtuvo la sesión de la pasarela.</summary>
    public const string Created = "Created";
    /// <summary>La pasarela entregó la sesión; el responsable puede pagar.</summary>
    public const string Pending = "Pending";
    /// <summary>Cobro confirmado por consulta autoritativa e imputado a las cuotas.</summary>
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Expired = "Expired";
    public const string Cancelled = "Cancelled";
    /// <summary>La pasarela no llegó a entregar una sesión de pago; nunca hubo forma de pagar.</summary>
    public const string Failed = "Failed";
    /// <summary>Resultado contradictorio o no imputable: las cuotas siguen protegidas hasta su resolución (SPEC-019).</summary>
    public const string Uncertain = "Uncertain";
    /// <summary>
    /// Incierto liberado como impago por resolución excepcional del superadministrador con evidencia (R6.6). Conserva el intento; un
    /// resultado oficial posterior crea una discrepancia y nunca una imputación automática.
    /// </summary>
    public const string Released = "Released";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
        { Created, Pending, Approved, Rejected, Expired, Cancelled, Failed, Uncertain, Released };

    /// <summary>Estados que mantienen protegidas las cuotas del checkout.</summary>
    public static readonly IReadOnlySet<string> Holding = new HashSet<string>(StringComparer.Ordinal) { Created, Pending, Uncertain };

    /// <summary>Estados finales que liberan las cuotas sin cancelarlas.</summary>
    public static readonly IReadOnlySet<string> Releasing = new HashSet<string>(StringComparer.Ordinal) { Rejected, Expired, Cancelled, Failed, Released };

    private static readonly Dictionary<string, string[]> Transitions = new(StringComparer.Ordinal)
    {
        [Created] = [Pending, Failed],
        [Pending] = [Approved, Rejected, Expired, Cancelled, Uncertain],
        [Uncertain] = [Released],
        [Released] = [],
        [Approved] = [],
        [Rejected] = [],
        [Expired] = [],
        [Cancelled] = [],
        [Failed] = [],
    };

    public static bool CanTransition(string from, string to) => Transitions.TryGetValue(from, out var next) && next.Contains(to, StringComparer.Ordinal);
}

/// <summary>
/// Operación online de un responsable sobre cuotas completas de una única disciplina (SPEC-017). El importe se congela al crearla (E3):
/// cada ítem conserva cuota y recargo a esa fecha, y el cargo de servicio del 5% a cargo del responsable (E2).
/// </summary>
public sealed class OnlineCheckout
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid GuardianId { get; init; }
    public required string Provider { get; init; }
    public required string Status { get; set; }
    /// <summary>Canal de pago elegido por el responsable (<see cref="CheckoutChannels"/>).</summary>
    public string Channel { get; init; } = CheckoutChannels.Redirect;
    /// <summary>Contenido del QR dinámico (EMVCo) que entrega la pasarela para el canal <see cref="CheckoutChannels.Qr"/>.</summary>
    public string? QrData { get; set; }
    public required string Currency { get; init; }
    /// <summary>Cuotas más recargos: lo que se imputa a las cuotas y percibe la disciplina antes del costo de pasarela.</summary>
    public required decimal FeesTotal { get; init; }
    /// <summary>Cargo de servicio de la plataforma (E2), informado a la pasarela como comisión del marketplace.</summary>
    public required decimal ServiceCharge { get; init; }
    public required decimal ServiceChargeRate { get; init; }
    /// <summary>Total que paga el responsable: <c>FeesTotal</c> + <c>ServiceCharge</c>.</summary>
    public required decimal Total { get; init; }
    public required DateOnly PricedOn { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public string? ProviderReference { get; set; }
    public string? RedirectUrl { get; set; }
    public string? ProviderPaymentId { get; set; }
    public Guid? PaymentId { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }
    public string? LastSyncError { get; set; }
    public string? StatusDetail { get; set; }
    public required string IdempotencyKey { get; init; }
    public required string RequestHash { get; init; }
    /// <summary>Cuenta receptora con la que se creó: un pago iniciado conserva su configuración (SPEC-017).</summary>
    public Guid? ConnectionId { get; init; }
    /// <summary>Desde cuándo está incierto: cuenta el plazo de alerta del proveedor (E8).</summary>
    public DateTimeOffset? UncertainSince { get; set; }
    /// <summary>Aviso de plazo superado ya enviado: se avisa una sola vez y no cambia el estado (AC-019-11).</summary>
    public DateTimeOffset? UncertainAlertedAt { get; set; }
    public long Version { get; set; }
}

public sealed class OnlineCheckoutItem
{
    public required Guid Id { get; init; }
    public required Guid CheckoutId { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid FeeId { get; init; }
    public required Guid EnrollmentId { get; init; }
    public required DateOnly Period { get; init; }
    public required decimal FeeAmount { get; init; }
    public required decimal LateCharge { get; init; }
    /// <summary><c>FeeAmount</c> + <c>LateCharge</c>.</summary>
    public required decimal Amount { get; init; }
    public required decimal ServiceCharge { get; init; }
    /// <summary>Protección de la cuota mientras el checkout está abierto. Un índice único parcial impide dos protecciones vigentes.</summary>
    public required bool HoldActive { get; set; }
}

/// <summary>Tasa estimada del costo de pasarela por proveedor (E2). Global, prospectiva y auditada; nunca reescribe pagos.</summary>
public sealed class GatewayCostRate
{
    public required Guid Id { get; init; }
    public required string Provider { get; init; }
    /// <summary>Fracción del total cobrado, con IVA incluido (por ejemplo 0,0761).</summary>
    public required decimal Rate { get; init; }
    public required DateTimeOffset EffectiveFrom { get; init; }
    public required string SetBy { get; init; }
    public required DateTimeOffset SetAt { get; init; }
    public string? Notes { get; init; }
}

/// <summary>Cálculo del cargo de servicio a cargo del responsable (E2, aprobada 2026-12-03).</summary>
public static class ServiceChargePolicy
{
    public const decimal Rate = 0.05m;

    public static decimal For(decimal amount) => decimal.Round(amount * Rate, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Desglose estimado para quien configura importes: el responsable paga importe + cargo; la pasarela descuenta su costo sobre ese
    /// total; el cargo va a la plataforma y la disciplina recibe el resto.
    /// </summary>
    public static NetEstimate Estimate(decimal amount, decimal? gatewayRate)
    {
        var charge = For(amount);
        var payerTotal = amount + charge;
        decimal? cost = gatewayRate is decimal rate ? decimal.Round(payerTotal * rate, 2, MidpointRounding.AwayFromZero) : null;
        return new NetEstimate(amount, charge, payerTotal, gatewayRate, cost, cost is decimal c ? amount - c : null);
    }
}

public sealed record NetEstimate(decimal Amount, decimal ServiceCharge, decimal PayerTotal, decimal? GatewayRate, decimal? EstimatedGatewayCost,
    decimal? EstimatedNet);

/// <summary>
/// Referencia externa enviada a la pasarela (<c>external_reference</c>): identifica club, disciplina y checkout para enrutar una
/// notificación sin datos personales. Sólo se lee desde la consulta autoritativa a la pasarela, nunca desde el webhook.
/// </summary>
/// <summary>
/// Referencia externa de un checkout: <c>tc2-</c> + club y checkout en base64url (48 caracteres). Mercado Pago (API de Orders) admite como
/// máximo 64 caracteres alfanuméricos, <c>-</c> y <c>_</c>, verificado en sandbox el 2026-12-03. La disciplina se obtiene del checkout.
/// </summary>
public static class CheckoutReference
{
    private const string Prefix = "tc2-";
    private const int EncodedGuidLength = 22;

    public static string Format(Guid clubId, Guid checkoutId) => Prefix + Encode(clubId) + Encode(checkoutId);

    public static bool TryParse(string? value, out Guid clubId, out Guid checkoutId)
    {
        clubId = checkoutId = Guid.Empty;
        if (value is null || value.Length != Prefix.Length + 2 * EncodedGuidLength || !value.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        return TryDecode(value.AsSpan(Prefix.Length, EncodedGuidLength), out clubId) && TryDecode(value.AsSpan(Prefix.Length + EncodedGuidLength), out checkoutId);
    }

    private static string Encode(Guid id) => Convert.ToBase64String(id.ToByteArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool TryDecode(ReadOnlySpan<char> text, out Guid id)
    {
        id = Guid.Empty;
        var base64 = text.ToString().Replace('-', '+').Replace('_', '/') + "==";
        Span<byte> bytes = stackalloc byte[18];
        if (!Convert.TryFromBase64String(base64, bytes, out var written) || written != 16) return false;
        id = new Guid(bytes[..16]);
        return Encode(id) == text.ToString();
    }
}

public static class InboxStatuses
{
    public const string Received = "Received";
    public const string Processed = "Processed";
    /// <summary>Tópico no soportado o pago ajeno a TuCuota: se conserva y no se procesa.</summary>
    public const string Ignored = "Ignored";
    /// <summary>Superó los reintentos: queda para revisión operativa (R6.5/R6.7).</summary>
    public const string Failed = "Failed";
}

/// <summary>
/// Notificación de pasarela aceptada (firma válida). Tabla global: llega sin club y se enruta tras la consulta autoritativa.
/// La unicidad por proveedor y clave descarta reenvíos.
/// </summary>
public sealed class GatewayInboxEvent
{
    public required Guid Id { get; init; }
    public required string Provider { get; init; }
    public required string EventKey { get; init; }
    public required string Type { get; init; }
    public required string Action { get; init; }
    public required string ResourceId { get; init; }
    public required DateTimeOffset ReceivedAt { get; init; }
    public required string Status { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public string? LastError { get; set; }
    public Guid? CheckoutId { get; set; }
    public Guid? ClubId { get; set; }
}

public static class OutboxStatuses
{
    public const string Pending = "Pending";
    public const string Dispatched = "Dispatched";
    public const string Failed = "Failed";
}

public static class OutboxTypes
{
    public const string OnlinePaymentApproved = "payment.online.approved";
}

/// <summary>Efecto posterior a un commit financiero (aviso), escrito en la misma transacción y despachado con reintentos.</summary>
public sealed class PaymentsOutboxMessage
{
    public required Guid Id { get; init; }
    public required string Type { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid ResourceId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required string Status { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? DispatchedAt { get; set; }
    public string? LastError { get; set; }
}

public static class ConnectionStatuses
{
    /// <summary>Cuenta receptora vigente: la única que inicia nuevos cobros de la disciplina.</summary>
    public const string Active = "Active";
    /// <summary>Reemplazada por una nueva cuenta validada; conserva su historia.</summary>
    public const string Replaced = "Replaced";
    /// <summary>Desvinculada por el administrador, por el proveedor o por autorización inválida.</summary>
    public const string Revoked = "Revoked";
    /// <summary>Venció sin poder renovarse.</summary>
    public const string Expired = "Expired";
}

/// <summary>
/// Conexión de una disciplina con su cuenta receptora en la pasarela (SPEC-017, E4–E6). Una sola activa por disciplina; los cambios
/// generan una conexión nueva y la anterior queda como historia. Los tokens se guardan cifrados y nunca salen del backend.
/// </summary>
public sealed class GatewayConnection
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string Provider { get; init; }
    public required string Status { get; set; }
    /// <summary>Identificador de la cuenta del vendedor en el proveedor (en Mercado Pago, <c>user_id</c> = <c>collector_id</c>).</summary>
    public required string SellerAccountId { get; init; }
    /// <summary>Descripción enmascarada para mostrar (alias o correo), sin datos sensibles.</summary>
    public required string SellerLabel { get; init; }
    public required string EncryptedAccessToken { get; set; }
    public string? EncryptedRefreshToken { get; set; }
    public required DateTimeOffset TokenExpiresAt { get; set; }
    public DateTimeOffset? LastRefreshedAt { get; set; }
    public required DateTimeOffset ActivatedAt { get; init; }
    public required string ActivatedBy { get; init; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? EndedBy { get; set; }
    public string? EndReason { get; set; }
    /// <summary>R6.5 (SPEC-018, E7): salud de la cuenta vigente, independiente de la vinculación.</summary>
    public string Health { get; set; } = ConnectionHealth.Operational;
    public int ConsecutiveFailures { get; set; }
    public DateTimeOffset? LastCheckedAt { get; set; }
    public string? LastCheckError { get; set; }
    public DateTimeOffset? HealthChangedAt { get; set; }
    /// <summary>Pago con QR: sucursal y caja creadas en la cuenta receptora. Sin caja, la disciplina no ofrece QR.</summary>
    public string? QrStoreId { get; set; }
    public string? QrPosExternalId { get; set; }
    public string? QrAddress { get; set; }
    public DateTimeOffset? QrConfiguredAt { get; set; }
    public string? QrConfiguredBy { get; set; }
    public long Version { get; set; }
}

/// <summary>Salud de una conexión vigente (E7). Sólo <see cref="Operational"/> inicia cobros.</summary>
public static class ConnectionHealth
{
    public const string Operational = "Operational";
    /// <summary>Fallas temporales consecutivas: se suspenden nuevos cobros hasta la próxima verificación exitosa.</summary>
    public const string Suspended = "Suspended";
    /// <summary>Configuración inválida confirmada por el proveedor (por ejemplo, la cuenta no puede cobrar).</summary>
    public const string Blocked = "Blocked";
}

public static class ProviderBlocks
{
    public const string None = "None";
    /// <summary>Impide nuevas vinculaciones; las conexiones válidas siguen cobrando (SPEC-018).</summary>
    public const string Commercial = "Commercial";
    /// <summary>Bloquea de inmediato los nuevos cobros de todas las disciplinas del proveedor.</summary>
    public const string Operational = "Operational";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { None, Commercial, Operational };
}

/// <summary>
/// Configuración global de un proveedor (SPEC-018): catálogo, deshabilitación global y monitoreo. Sólo inserción: la versión más reciente
/// rige y las anteriores son la historia (valor anterior, nuevo, fecha y responsable).
/// </summary>
public sealed class GatewayProviderSetting
{
    public const int DefaultMonitorIntervalMinutes = 15;
    public const int DefaultFailureThreshold = 3;

    public required Guid Id { get; init; }
    public required string Provider { get; init; }
    public required bool CatalogEnabled { get; init; }
    public required string GlobalBlock { get; init; }
    public required int MonitorIntervalMinutes { get; init; }
    public required int FailureThreshold { get; init; }
    /// <summary>Reactivación tras un bloqueo operativo global: cada conexión vuelve a cobrar recién después de validarse (AC-018-15/16).</summary>
    /// <remarks>Fecha de esa reactivación; se conserva en las versiones siguientes mientras no vuelva a bloquearse.</remarks>
    public DateTimeOffset? RevalidateSince { get; init; }
    /// <summary>Horas de incertidumbre antes de alertar a la disciplina y al superadministrador (E8: 48 h).</summary>
    public int UncertainAlertHours { get; init; } = EvidencePolicy.DefaultUncertainAlertHours;
    public required string Reason { get; init; }
    public required string SetBy { get; init; }
    public required DateTimeOffset SetAt { get; init; }

    public static GatewayProviderSetting Default(string provider) => new()
    {
        Id = Guid.Empty, Provider = provider, CatalogEnabled = true, GlobalBlock = ProviderBlocks.None,
        MonitorIntervalMinutes = DefaultMonitorIntervalMinutes, FailureThreshold = DefaultFailureThreshold, Reason = "default", SetBy = "system",
        SetAt = DateTimeOffset.MinValue,
    };
}

/// <summary>
/// Desafío de activación de cuenta receptora: OTP al correo del administrador (E4) y luego estado OAuth de un solo uso.
/// Sólo guarda hashes.
/// </summary>
public sealed class GatewayConnectionChallenge
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string AdministratorId { get; init; }
    public required string Provider { get; init; }
    public required string CodeHash { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public int Attempts { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? StateHash { get; set; }
    public DateTimeOffset? StateExpiresAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public string? Result { get; set; }
}
