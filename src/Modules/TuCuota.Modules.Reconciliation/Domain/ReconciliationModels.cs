namespace TuCuota.Modules.Reconciliation.Domain;

/// <summary>Estado de la liquidación de un cobro online, independiente del estado del pago (SPEC-009, AC-009-01).</summary>
public static class SettlementStatuses
{
    /// <summary>Aprobado y todavía sin liberar a la cuenta receptora.</summary>
    public const string Pending = "Pending";
    /// <summary>Liberado a la cuenta receptora.</summary>
    public const string Settled = "Settled";
    /// <summary>La pasarela no informa el cobro (operación faltante).</summary>
    public const string Missing = "Missing";
    /// <summary>La pasarela informa una devolución o contracargo posterior a la aprobación.</summary>
    public const string Reversed = "Reversed";
    public static readonly IReadOnlyList<string> All = [Pending, Settled, Missing, Reversed];
}

/// <summary>
/// R6.7 — Liquidación conciliada de un pago online aprobado. Es el estado vigente; cada consulta queda además en los ítems de ejecución.
/// Nunca modifica el pago original.
/// </summary>
public sealed class Settlement
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid CheckoutId { get; init; }
    public required Guid PaymentId { get; init; }
    public required string Provider { get; init; }
    public required string ExternalReference { get; init; }
    public string? ProviderPaymentId { get; set; }
    /// <summary>Destinatario: la cuenta receptora de la disciplina con la que se cobró.</summary>
    public string? Recipient { get; init; }
    public required DateTimeOffset ApprovedAt { get; init; }
    public required DateOnly PaidOn { get; init; }
    /// <summary>Importe que pagó el responsable (cuotas + cargo de servicio).</summary>
    public required decimal ExpectedGross { get; init; }
    /// <summary>Cargo de servicio esperado para TuCuota (E2).</summary>
    public required decimal ExpectedPlatformFee { get; init; }
    /// <summary>Importe de cuotas imputado (lo que recauda la disciplina antes del costo de pasarela).</summary>
    public required decimal FeesAmount { get; init; }
    public required string Currency { get; init; }
    public required string Status { get; set; }
    public decimal? SettledGross { get; set; }
    public decimal? GatewayFee { get; set; }
    public decimal? PlatformFee { get; set; }
    public decimal? NetAmount { get; set; }
    public DateTimeOffset? ExpectedReleaseAt { get; set; }
    public DateTimeOffset? SettledAt { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? LastCheckedAt { get; set; }
    public Guid? LastRunId { get; set; }
    public string? LastError { get; set; }
    public long Version { get; set; }
}

public static class DifferenceKinds
{
    /// <summary>El importe cobrado o el cargo de servicio liquidado no coincide con el esperado.</summary>
    public const string AmountMismatch = "AmountMismatch";
    /// <summary>La pasarela no informa un cobro que TuCuota registró como aprobado.</summary>
    public const string MissingOperation = "MissingOperation";
    /// <summary>La liberación del dinero superó su fecha prevista.</summary>
    public const string PendingSettlement = "PendingSettlement";
    /// <summary>Devolución o contracargo posterior a la aprobación.</summary>
    public const string Reversed = "Reversed";
    /// <summary>R6.6: cobro informado después de liberar un pago incierto.</summary>
    public const string ApprovedAfterRelease = "ApprovedAfterRelease";
    public static readonly IReadOnlyList<string> All = [AmountMismatch, MissingOperation, PendingSettlement, Reversed, ApprovedAfterRelease];
}

/// <summary>E11 (aprobada 2026-12-03): <c>Detected → InReview → Resolved</c>. Sólo el superadministrador reabre, creando un registro nuevo.</summary>
public static class DifferenceStatuses
{
    public const string Detected = "Detected";
    public const string InReview = "InReview";
    public const string Resolved = "Resolved";
    public static readonly IReadOnlyList<string> All = [Detected, InReview, Resolved];
}

/// <summary>Diferencia de conciliación (SPEC-009). Identifica operación, club, disciplina y destinatario; nunca altera el pago.</summary>
public sealed class ReconciliationDifference
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string Provider { get; init; }
    public required string Kind { get; init; }
    public required Guid CheckoutId { get; init; }
    public Guid? PaymentId { get; init; }
    public Guid? SettlementId { get; init; }
    /// <summary>Referencia de la operación: identificador del pago en la pasarela o referencia externa.</summary>
    public required string OperationReference { get; set; }
    public string? Recipient { get; init; }
    public required decimal ExpectedAmount { get; set; }
    public decimal? SettledAmount { get; set; }
    public required decimal DifferenceAmount { get; set; }
    /// <summary>Huella de la situación detectada: la misma situación nunca crea otra diferencia (AC-010-14).</summary>
    public required string Fingerprint { get; set; }
    public string? Detail { get; set; }
    public required string Status { get; set; }
    public required DateTimeOffset DetectedAt { get; init; }
    public Guid? DetectedByRunId { get; init; }
    public required DateTimeOffset LastSeenAt { get; set; }
    /// <summary>La última consulta ya no observa la situación. No resuelve: resolver exige tipo, motivo y responsable.</summary>
    public DateTimeOffset? ClearedAt { get; set; }
    public DateTimeOffset? AlertedAt { get; set; }
    public string? ReviewStartedBy { get; set; }
    public DateTimeOffset? ReviewStartedAt { get; set; }
    public Guid? ResolutionTypeId { get; set; }
    /// <summary>Nombre y descripción del tipo al resolver: la historia no cambia si el catálogo cambia (AC-009-13).</summary>
    public string? ResolutionTypeName { get; set; }
    public string? ResolutionTypeDescription { get; set; }
    public string? ResolutionReason { get; set; }
    public string? ResolvedBy { get; set; }
    public string? ResolvedRole { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public Guid? ReopenedFromId { get; init; }
    public string? ReopenReason { get; init; }
    public string? ReopenedBy { get; init; }
    /// <summary>En una resuelta que se reabrió: el registro nuevo que la continúa.</summary>
    public Guid? ReopenedById { get; set; }
    public long Version { get; set; }
}

/// <summary>Catálogo global de tipos de resolución (SPEC-009). No se borran: se desactivan.</summary>
public sealed class ResolutionType
{
    public required Guid Id { get; init; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public required bool IsActive { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
    public long Version { get; set; }
}

/// <summary>Historia de cambios del catálogo: usuario, fecha y valores anterior y nuevo (AC-009-11). Sólo inserción.</summary>
public sealed class ResolutionTypeChange
{
    public required Guid Id { get; init; }
    public required Guid ResolutionTypeId { get; init; }
    public required string ChangedBy { get; init; }
    public required DateTimeOffset ChangedAt { get; init; }
    public string? Before { get; init; }
    public required string After { get; init; }
}

public static class RunTriggers
{
    public const string Automatic = "Automatic";
    public const string Manual = "Manual";
}

public static class RunModes
{
    public const string AllPending = "AllPending";
    public const string DateRange = "DateRange";
    public const string Operation = "Operation";
}

public static class RunResults
{
    public const string Running = "Running";
    public const string Succeeded = "Succeeded";
    /// <summary>Algunas operaciones no pudieron consultarse; quedan para otra ejecución.</summary>
    public const string PartiallyFailed = "PartiallyFailed";
    /// <summary>La pasarela no respondió: no se alteró ningún estado (AC-010-07).</summary>
    public const string Failed = "Failed";
    /// <summary>Otra ejecución incompatible estaba en curso sobre la disciplina (AC-010-08).</summary>
    public const string Skipped = "Skipped";
}

/// <summary>Programación automática: una fila por horario, así que dos instancias nunca ejecutan el mismo turno (E12).</summary>
public sealed class ReconciliationSchedule
{
    public required DateTimeOffset ScheduledFor { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; set; }
    public int Disciplines { get; set; }
    public int Failures { get; set; }
}

/// <summary>Ejecución de conciliación sobre una disciplina (SPEC-010): quién, cuándo, alcance, parámetros, resultado y conteos.</summary>
public sealed class ReconciliationRun
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string Provider { get; init; }
    public required string Trigger { get; init; }
    public DateTimeOffset? ScheduledFor { get; init; }
    public required string Mode { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? Operation { get; init; }
    public string? RequestedBy { get; init; }
    public string? RequestedRole { get; init; }
    public string? CorrelationId { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; set; }
    public required string Result { get; set; }
    public int Processed { get; set; }
    public int Settled { get; set; }
    public int Pending { get; set; }
    public int Missing { get; set; }
    public int Reversed { get; set; }
    public int Errors { get; set; }
    public int DifferencesCreated { get; set; }
    public int DifferencesUpdated { get; set; }
    public string? ErrorSummary { get; set; }
}

/// <summary>Resultado por operación dentro de una ejecución. Sólo inserción.</summary>
public sealed class ReconciliationRunItem
{
    public required Guid Id { get; init; }
    public required Guid RunId { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid CheckoutId { get; init; }
    public required string Outcome { get; init; }
    public string? Detail { get; init; }
    public required DateTimeOffset CheckedAt { get; init; }
}

/// <summary>
/// Configuración global (SPEC-010, E12), de sólo inserción: la vigente es la última y la anterior queda como historia. Frecuencia anclada a las
/// 06:00 de Buenos Aires; plazo de alerta en días calendario evaluado a las 00:00 de Buenos Aires.
/// </summary>
public sealed class ReconciliationSetting
{
    public const int DefaultIntervalHours = 24;
    public const int DefaultAlertDays = 3;
    public static readonly IReadOnlyList<int> AllowedIntervals = [6, 12, 24];
    public const int MinAlertDays = 1;
    public const int MaxAlertDays = 30;

    public required Guid Id { get; init; }
    public required int IntervalHours { get; init; }
    public required int AlertDays { get; init; }
    public required string ChangedBy { get; init; }
    public required DateTimeOffset ChangedAt { get; init; }
    public string? Reason { get; init; }

    public static ReconciliationSetting Default() => new()
    {
        Id = Guid.Empty, IntervalHours = DefaultIntervalHours, AlertDays = DefaultAlertDays, ChangedBy = "system", ChangedAt = DateTimeOffset.UnixEpoch,
    };
}

/// <summary>Auditoría de intervenciones sobre diferencias y ejecuciones manuales. Sólo inserción.</summary>
public sealed class ReconciliationAuditEvent
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required string Action { get; init; }
    public required string ActorId { get; init; }
    public required string ActorRole { get; init; }
    public required string ResourceType { get; init; }
    public required string ResourceId { get; init; }
    public string? Before { get; init; }
    public string? After { get; init; }
    public string? CorrelationId { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
}

/// <summary>Horarios en Buenos Aires (UTC−3, sin horario de verano desde 2009) para la programación y el plazo en días calendario (E12).</summary>
public static class ReconciliationCalendar
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(-3);
    public const int AnchorHour = 6;

    public static DateOnly LocalDate(DateTimeOffset instant) => DateOnly.FromDateTime(instant.ToOffset(Offset).DateTime);

    /// <summary>Último horario programado no posterior a <paramref name="now"/>: 06:00 BA más múltiplos del intervalo.</summary>
    public static DateTimeOffset LastSlot(DateTimeOffset now, int intervalHours)
    {
        var local = now.ToOffset(Offset);
        var anchor = new DateTimeOffset(local.Year, local.Month, local.Day, AnchorHour, 0, 0, Offset);
        if (anchor > local) anchor = anchor.AddDays(-1);
        var steps = (int)Math.Floor((local - anchor).TotalHours / intervalHours);
        return anchor.AddHours(steps * intervalHours).ToUniversalTime();
    }

    /// <summary>Días calendario de Buenos Aires desde la detección.</summary>
    public static int DaysSince(DateTimeOffset detectedAt, DateTimeOffset now) => LocalDate(now).DayNumber - LocalDate(detectedAt).DayNumber;
}
