using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Reserva de mesa (quiosque/bar) ou de vaga (estacionamento) feita por
/// uma conta visitante num local com reservas ligadas
/// (<see cref="ParkingLot.ReservationsEnabled"/>). Reserva exige conta —
/// não existe reserva anônima — e nasce <see cref="StatusPending"/>: o
/// dono confirma ou recusa (com motivo). Sem pagamento, sinal ou multa
/// nesta versão: é um pedido organizado, não uma cobrança.
///
/// Ciclo de vida (<see cref="Status"/>, texto com os códigos da API):
/// - pending → confirmed (dono confirma) ou rejected (dono recusa, com
///   motivo obrigatório) ou cancelled (visitante ou dono, antes do
///   início) ou expired (o início passou sem decisão — preguiçoso: a
///   Application marca ao listar/agir, sem job em segundo plano);
/// - confirmed → cancelled (visitante ou dono, antes do início),
///   completed (dono marca que a pessoa veio, depois do início) ou
///   noShow (dono marca que não apareceu, depois do início);
/// - rejected/cancelled/completed/noShow/expired são finais.
///
/// Capacidade (regra da Application, com lock da linha do local):
/// pendentes não expiradas + confirmadas sobrepostas ao intervalo
/// consomem a capacidade do local — estacionamento consome
/// <see cref="PartySize"/> unidades (vagas) por reserva; quiosque/bar
/// consome 1 mesa por reserva (<see cref="PartySize"/> é só o tamanho
/// do grupo, para o dono preparar a mesa).
///
/// FKs em cascata dos dois lados: excluir a conta apaga as reservas
/// dela e apagar o local apaga as reservas dele. Sem multiple cascade
/// paths: conta → local é Restrict, então até a reserva o caminho em
/// cascata é só o direto de cada lado.
/// </summary>
public class Reservation
{
    public const string StatusPending = "pending";
    public const string StatusConfirmed = "confirmed";
    public const string StatusRejected = "rejected";
    public const string StatusCancelled = "cancelled";
    public const string StatusCompleted = "completed";
    public const string StatusNoShow = "noShow";
    public const string StatusExpired = "expired";

    /// <summary>Todos os status válidos (filtro da lista do dono).</summary>
    public static readonly IReadOnlyList<string> AllStatuses =
    [
        StatusPending, StatusConfirmed, StatusRejected, StatusCancelled,
        StatusCompleted, StatusNoShow, StatusExpired,
    ];

    /// <summary>Durações aceitas, em minutos (1h, 2h, 3h ou 4h).</summary>
    public static readonly IReadOnlyList<int> AllowedDurationMinutes =
        [60, 120, 180, 240];

    public const int MinPartySize = 1;
    public const int MaxPartySize = 20;
    public const int MaxPhoneLength = 20;
    public const int MaxNoteLength = 300;
    public const int MaxStatusReasonLength = 500;

    /// <summary>Teto de serviços num mesmo agendamento de estúdio.</summary>
    public const int MaxStudioServices = 10;

    /// <summary>
    /// Teto do snapshot resumido em ServiceName (nomes unidos com
    /// " + "): 10 serviços de nome máximo cabem com folga.
    /// </summary>
    public const int MaxServiceNameSnapshotLength = 1000;

    private Reservation() { } // EF Core

    private Reservation(Guid parkingLotId, Guid userId, DateTime startsAtUtc,
        DateTime endsAtUtc, int partySize, string? phone, string? note,
        DateTime createdAtUtc, string status = StatusPending,
        Guid? serviceId = null, Guid? professionalId = null,
        string? serviceName = null, int? serviceDurationMinutes = null,
        decimal? servicePrice = null, string? professionalName = null)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        UserId = userId;
        StartsAtUtc = startsAtUtc;
        EndsAtUtc = endsAtUtc;
        PartySize = partySize;
        Phone = phone;
        Note = note;
        Status = status;
        ServiceId = serviceId;
        ProfessionalId = professionalId;
        ServiceName = serviceName;
        ServiceDurationMinutes = serviceDurationMinutes;
        ServicePrice = servicePrice;
        ProfessionalName = professionalName;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }

    /// <summary>Conta visitante que pediu a reserva (nunca o dono do local).</summary>
    public Guid UserId { get; private set; }

    /// <summary>Início pedido (UTC).</summary>
    public DateTime StartsAtUtc { get; private set; }

    /// <summary>Fim do intervalo (UTC): início + duração escolhida.</summary>
    public DateTime EndsAtUtc { get; private set; }

    /// <summary>
    /// Pessoas do grupo (1–20). No estacionamento é também quantas vagas
    /// a reserva consome da capacidade; no quiosque/bar é só o tamanho
    /// da mesa (a reserva consome 1 mesa, qualquer que seja o grupo).
    /// </summary>
    public int PartySize { get; private set; }

    /// <summary>Telefone de contato opcional, como informado pelo visitante.</summary>
    public string? Phone { get; private set; }

    /// <summary>Observação opcional do visitante (até 300 caracteres).</summary>
    public string? Note { get; private set; }

    /// <summary>Status atual (códigos no resumo da classe).</summary>
    public string Status { get; private set; } = StatusPending;

    /// <summary>
    /// Motivo da recusa (obrigatório ao recusar) ou do cancelamento pelo
    /// dono (opcional); null nos demais casos.
    /// </summary>
    public string? StatusReason { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    /// <summary>
    /// Quando uma pessoa decidiu pela última vez (confirmar, recusar,
    /// cancelar, concluir ou marcar falta); null enquanto pendente sem
    /// decisão. Expirar (sistema) não carimba aqui.
    /// </summary>
    public DateTime? DecidedAtUtc { get; private set; }

    // ----- agendamento de estúdio de beleza (agenda de verdade) -----
    // Reserva genérica tem os seis campos nulos. Agendamento de estúdio
    // aponta para o serviço (MenuItem) e o profissional escolhidos e
    // guarda SNAPSHOT de nome/duração/preço/profissional: editar ou
    // excluir o serviço/profissional depois não reescreve o histórico
    // (a FK vira null na exclusão — SetNull no PostgreSQL; no SQL
    // Server a Application desvincula antes, ver ReservationConfiguration).

    /// <summary>Serviço agendado (MenuItem); null na reserva genérica ou se excluído.</summary>
    public Guid? ServiceId { get; private set; }

    /// <summary>Profissional do agendamento; null na genérica ou se excluído.</summary>
    public Guid? ProfessionalId { get; private set; }

    /// <summary>Snapshot do nome do serviço no ato do agendamento.</summary>
    public string? ServiceName { get; private set; }

    /// <summary>Snapshot da duração do serviço (5–480), que é a duração do intervalo.</summary>
    public int? ServiceDurationMinutes { get; private set; }

    /// <summary>Snapshot do preço do serviço (0 = "consultar", como no cardápio).</summary>
    public decimal? ServicePrice { get; private set; }

    /// <summary>Snapshot do nome do profissional no ato do agendamento.</summary>
    public string? ProfessionalName { get; private set; }

    /// <summary>É agendamento de estúdio (tem snapshot de serviço)?</summary>
    public bool IsStudioBooking => ServiceName is not null;

    /// <summary>
    /// Serviços do agendamento de estúdio, um snapshot por serviço na
    /// ordem escolhida (vazio na reserva genérica). As colunas
    /// ServiceId/ServiceName/ServiceDurationMinutes/ServicePrice são
    /// o resumo legado: primeiro serviço, nomes unidos e totais.
    /// </summary>
    public List<ReservationServiceItem> Services { get; private set; } = [];

    public ParkingLot? ParkingLot { get; private set; }
    public User? User { get; private set; }
    public MenuItem? Service { get; private set; }
    public StudioProfessional? Professional { get; private set; }

    /// <summary>Duração do intervalo em minutos (60/120/180/240).</summary>
    public int DurationMinutes => (int)(EndsAtUtc - StartsAtUtc).TotalMinutes;

    /// <summary>Pendente cujo início já passou: vira expired (preguiçoso).</summary>
    public bool IsPendingPastStart(DateTime nowUtc) =>
        Status == StatusPending && StartsAtUtc <= AsUtc(nowUtc);

    public static Reservation Create(Guid parkingLotId, Guid userId,
        DateTime startsAtUtc, int durationMinutes, int partySize,
        string? phone, string? note, DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        if (userId == Guid.Empty)
            throw new DomainException("Conta visitante é obrigatória.");
        if (!AllowedDurationMinutes.Contains(durationMinutes))
            throw new DomainException(
                "A duração da reserva (durationMinutes) deve ser 60, 120, 180 ou 240 minutos.");
        if (partySize is < MinPartySize or > MaxPartySize)
            throw new DomainException(
                $"A quantidade de pessoas (partySize) deve ser de {MinPartySize} a {MaxPartySize}.");
        var trimmedPhone = TrimOrNull(phone);
        if (trimmedPhone is { Length: > MaxPhoneLength })
            throw new DomainException(
                $"O telefone deve ter no máximo {MaxPhoneLength} caracteres.");
        var trimmedNote = TrimOrNull(note);
        if (trimmedNote is { Length: > MaxNoteLength })
            throw new DomainException(
                $"A observação deve ter no máximo {MaxNoteLength} caracteres.");

        var starts = AsUtc(startsAtUtc);
        return new Reservation(parkingLotId, userId, starts,
            starts.AddMinutes(durationMinutes), partySize, trimmedPhone,
            trimmedNote, AsUtc(nowUtc));
    }

    /// <summary>
    /// Agendamento de estúdio de beleza com UM serviço (atalho do
    /// desenho original; o fluxo atual aceita vários — ver a
    /// sobrecarga com lista).
    /// </summary>
    public static Reservation CreateStudioBooking(Guid parkingLotId, Guid userId,
        DateTime startsAtUtc, Guid serviceId, string serviceName,
        int serviceDurationMinutes, decimal servicePrice,
        Guid professionalId, string professionalName,
        bool autoConfirm, string? phone, string? note, DateTime nowUtc) =>
        CreateStudioBooking(parkingLotId, userId, startsAtUtc,
            [new StudioBookingServiceSnapshot(serviceId, serviceName,
                serviceDurationMinutes, servicePrice)],
            professionalId, professionalName, autoConfirm, phone, note, nowUtc);

    /// <summary>
    /// Agendamento de estúdio de beleza com 1..N serviços no mesmo
    /// atendimento (corte + barba): a duração do intervalo é a SOMA
    /// das durações, o preço gravado é o total e cada serviço ganha
    /// seu snapshot em <see cref="Services"/>, na ordem escolhida.
    /// partySize é sempre 1 (um cliente por horário com o
    /// profissional) e o status nasce confirmed quando o estúdio
    /// confirma automaticamente, senão pending. Grade/bloqueio/
    /// sobreposição são regras da Application (com lock do local);
    /// aqui ficam as invariantes do registro e dos snapshots.
    /// </summary>
    public static Reservation CreateStudioBooking(Guid parkingLotId, Guid userId,
        DateTime startsAtUtc,
        IReadOnlyList<StudioBookingServiceSnapshot> services,
        Guid professionalId, string professionalName,
        bool autoConfirm, string? phone, string? note, DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        if (userId == Guid.Empty)
            throw new DomainException("Conta visitante é obrigatória.");
        if (services is null || services.Count == 0)
            throw new DomainException(
                "Escolha pelo menos um serviço para agendar.");
        if (services.Count > MaxStudioServices)
            throw new DomainException(
                $"Um agendamento pode ter no máximo {MaxStudioServices} serviços.");
        if (services.Select(service => service.ServiceId).Distinct().Count()
            != services.Count)
            throw new DomainException(
                "O mesmo serviço não pode entrar duas vezes no agendamento.");
        if (professionalId == Guid.Empty)
            throw new DomainException("Profissional é obrigatório.");
        var snapshots = services.Select(service =>
        {
            if (service.ServiceId == Guid.Empty)
                throw new DomainException("Serviço é obrigatório.");
            MenuItem.ValidateDuration(service.DurationMinutes);
            var name = TrimOrNull(service.Name)
                ?? throw new DomainException("Nome do serviço é obrigatório.");
            return service with { Name = name };
        }).ToList();
        var trimmedProfessional = TrimOrNull(professionalName)
            ?? throw new DomainException("Nome do profissional é obrigatório.");
        var trimmedPhone = TrimOrNull(phone);
        if (trimmedPhone is { Length: > MaxPhoneLength })
            throw new DomainException(
                $"O telefone deve ter no máximo {MaxPhoneLength} caracteres.");
        var trimmedNote = TrimOrNull(note);
        if (trimmedNote is { Length: > MaxNoteLength })
            throw new DomainException(
                $"A observação deve ter no máximo {MaxNoteLength} caracteres.");

        var totalDuration = snapshots.Sum(service => service.DurationMinutes);
        var totalPrice = snapshots.Sum(service => service.Price);
        var summaryName = string.Join(" + ",
            snapshots.Select(service => service.Name));
        var starts = AsUtc(startsAtUtc);
        var created = new Reservation(parkingLotId, userId, starts,
            starts.AddMinutes(totalDuration), partySize: 1,
            trimmedPhone, trimmedNote, AsUtc(nowUtc),
            autoConfirm ? StatusConfirmed : StatusPending,
            snapshots[0].ServiceId, professionalId, summaryName,
            totalDuration, totalPrice, trimmedProfessional);
        for (var index = 0; index < snapshots.Count; index++)
        {
            var snapshot = snapshots[index];
            created.Services.Add(new ReservationServiceItem(
                created.Id, snapshot.ServiceId, snapshot.Name,
                snapshot.DurationMinutes, snapshot.Price, index));
        }
        if (autoConfirm)
            created.DecidedAtUtc = created.CreatedAtUtc;
        return created;
    }

    /// <summary>
    /// Remarca um agendamento de estúdio pendente/confirmado que ainda
    /// não começou: novo início (e, opcionalmente, outro profissional,
    /// com snapshot atualizado), mantendo a duração do serviço. A
    /// conferência de slot livre é da Application, com lock do local.
    /// </summary>
    public void RescheduleStudioBooking(DateTime newStartsAtUtc,
        Guid? professionalId, string? professionalName, DateTime nowUtc)
    {
        if (!IsStudioBooking)
            throw new DomainException(
                "Só agendamento de estúdio de beleza pode ser remarcado assim.");
        if (Status is not (StatusPending or StatusConfirmed))
            throw new DomainException(
                $"Este agendamento está {StatusLabel(Status)} e não pode ser remarcado.");
        var now = AsUtc(nowUtc);
        if (StartsAtUtc <= now)
            throw new DomainException(
                "Este agendamento já começou e não pode mais ser remarcado.");
        var starts = AsUtc(newStartsAtUtc);
        if (starts <= now)
            throw new DomainException(
                "O novo horário do agendamento deve ser no futuro.");
        var duration = ServiceDurationMinutes ?? DurationMinutes;
        StartsAtUtc = starts;
        EndsAtUtc = starts.AddMinutes(duration);
        if (professionalId is { } newProfessionalId)
        {
            if (newProfessionalId == Guid.Empty)
                throw new DomainException("Profissional é obrigatório.");
            ProfessionalId = newProfessionalId;
            ProfessionalName = TrimOrNull(professionalName)
                ?? throw new DomainException("Nome do profissional é obrigatório.");
        }
        UpdatedAtUtc = now;
    }

    /// <summary>Dono confirma um pedido pendente.</summary>
    public void Confirm(DateTime nowUtc)
    {
        RequirePending("confirmar");
        Status = StatusConfirmed;
        Touch(nowUtc, decided: true);
    }

    /// <summary>Dono recusa um pedido pendente, com motivo obrigatório.</summary>
    public void Reject(string? reason, DateTime nowUtc)
    {
        RequirePending("recusar");
        var trimmed = TrimOrNull(reason)
            ?? throw new DomainException(
                "Informe o motivo da recusa para o visitante saber o porquê.");
        if (trimmed.Length > MaxStatusReasonLength)
            throw new DomainException(
                $"O motivo deve ter no máximo {MaxStatusReasonLength} caracteres.");
        Status = StatusRejected;
        StatusReason = trimmed;
        Touch(nowUtc, decided: true);
    }

    /// <summary>Visitante cancela a própria reserva pendente/confirmada, antes do início.</summary>
    public void CancelByVisitor(DateTime nowUtc)
    {
        RequireCancellable(nowUtc, byOwner: false);
        Status = StatusCancelled;
        Touch(nowUtc, decided: true);
    }

    /// <summary>Dono cancela reserva pendente/confirmada, antes do início; motivo opcional.</summary>
    public void CancelByOwner(string? reason, DateTime nowUtc)
    {
        RequireCancellable(nowUtc, byOwner: true);
        var trimmed = TrimOrNull(reason);
        if (trimmed is { Length: > MaxStatusReasonLength })
            throw new DomainException(
                $"O motivo deve ter no máximo {MaxStatusReasonLength} caracteres.");
        Status = StatusCancelled;
        StatusReason = trimmed;
        Touch(nowUtc, decided: true);
    }

    /// <summary>Dono marca que a pessoa veio (confirmada, depois do início).</summary>
    public void Complete(DateTime nowUtc)
    {
        RequireConfirmedAfterStart(nowUtc, "concluir");
        Status = StatusCompleted;
        Touch(nowUtc, decided: true);
    }

    /// <summary>Dono marca que a pessoa não apareceu (confirmada, depois do início).</summary>
    public void MarkNoShow(DateTime nowUtc)
    {
        RequireConfirmedAfterStart(nowUtc, "marcar falta");
        Status = StatusNoShow;
        Touch(nowUtc, decided: true);
    }

    /// <summary>
    /// Expira preguiçosamente: pendente com início já passado vira
    /// expired. Devolve true se mudou (quem chama persiste). Não é
    /// decisão de pessoa: <see cref="DecidedAtUtc"/> fica como está.
    /// </summary>
    public bool ExpireIfPendingPastStart(DateTime nowUtc)
    {
        if (!IsPendingPastStart(nowUtc))
            return false;
        Status = StatusExpired;
        UpdatedAtUtc = AsUtc(nowUtc);
        return true;
    }

    private void RequirePending(string action)
    {
        if (Status != StatusPending)
            throw new DomainException(
                $"Só uma reserva pendente pode ser {PastParticiple(action)}; " +
                $"esta está {StatusLabel(Status)}.");
    }

    private void RequireCancellable(DateTime nowUtc, bool byOwner)
    {
        if (Status is not (StatusPending or StatusConfirmed))
            throw new DomainException(
                $"Esta reserva está {StatusLabel(Status)} e não pode ser cancelada.");
        if (AsUtc(nowUtc) >= StartsAtUtc)
            throw new DomainException(byOwner
                ? "A reserva já começou e não pode mais ser cancelada; " +
                  "marque como concluída ou falta."
                : "A reserva já começou e não pode mais ser cancelada.");
    }

    private void RequireConfirmedAfterStart(DateTime nowUtc, string action)
    {
        if (Status != StatusConfirmed)
            throw new DomainException(
                $"Só uma reserva confirmada pode ser {PastParticiple(action)}; " +
                $"esta está {StatusLabel(Status)}.");
        if (AsUtc(nowUtc) < StartsAtUtc)
            throw new DomainException(
                "A reserva ainda não começou; só dá para concluir ou marcar " +
                "falta depois do horário de início.");
    }

    private void Touch(DateTime nowUtc, bool decided)
    {
        UpdatedAtUtc = AsUtc(nowUtc);
        if (decided)
            DecidedAtUtc = UpdatedAtUtc;
    }

    private static string PastParticiple(string action) => action switch
    {
        "confirmar" => "confirmada",
        "recusar" => "recusada",
        "concluir" => "concluída",
        "marcar falta" => "marcada como falta",
        _ => action,
    };

    /// <summary>Nome do status em português, para mensagens ao usuário.</summary>
    public static string StatusLabel(string status) => status switch
    {
        StatusPending => "pendente",
        StatusConfirmed => "confirmada",
        StatusRejected => "recusada",
        StatusCancelled => "cancelada",
        StatusCompleted => "concluída",
        StatusNoShow => "marcada como falta",
        StatusExpired => "expirada",
        _ => status,
    };

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
