using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Local pertencente a um <see cref="User"/>: um estacionamento, um
/// quiosque de praia ou um bar (ver <see cref="PlaceType"/>). A entidade e
/// a tabela mantêm o nome histórico ParkingLot/ParkingLots por
/// compatibilidade — renomear quebraria migrations, rotas e o front sem
/// ganho para o usuário.
/// </summary>
public class ParkingLot
{
    private ParkingLot() { } // EF Core

    private ParkingLot(Guid ownerId, PlaceType type, string name, string address,
        string? neighborhood, double latitude, double longitude, string? phone,
        string? whatsApp, string? openingHours)
    {
        Id = Guid.NewGuid();
        OwnerId = ownerId;
        Type = type;
        Name = name;
        Address = address;
        Neighborhood = neighborhood;
        Latitude = latitude;
        Longitude = longitude;
        Phone = phone;
        WhatsApp = whatsApp;
        OpeningHours = openingHours;
        IsActive = true;
        ApprovalStatus = PlaceApprovalStatus.Pending;
        CreatedAt = DateTime.UtcNow;
        SubmittedAtUtc = CreatedAt;
        UpdatedAt = CreatedAt;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }

    /// <summary>Tipo do local; definido na criação e imutável depois.</summary>
    public PlaceType Type { get; private set; }

    public string Name { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public string? Neighborhood { get; private set; }

    /// <summary>
    /// CEP do local, normalizado no formato "00000-000"; null = não
    /// informado. A Application normaliza a entrada (aceita com ou sem
    /// hífen); aqui fica a invariante do formato gravado.
    /// </summary>
    public string? PostalCode { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public string? Phone { get; private set; }
    public string? WhatsApp { get; private set; }
    public string? OpeningHours { get; private set; }
    public string? PhotoUrl { get; private set; }
    /// <summary>Comodidades oferecidas (flags); None = nenhuma informada.</summary>
    public Amenities Amenities { get; private set; }

    /// <summary>Descrição livre do local (até 600 caracteres); null = não informada.</summary>
    public string? Description { get; private set; }

    /// <summary>
    /// Faixa de preço de quiosque/bar (1 = mais barato … 4 = mais caro);
    /// null = não informada. Estacionamento não usa: sempre null (o preço
    /// dele é a tabela de preços).
    /// </summary>
    public int? PriceLevel { get; private set; }

    /// <summary>
    /// Movimento ao vivo informado pelo dono (quiosque/bar).
    /// Estacionamento não usa: sempre <see cref="LiveStatus.Unknown"/>.
    /// </summary>
    public LiveStatus LiveStatus { get; private set; }

    /// <summary>
    /// Quando o movimento foi informado pela última vez (UTC); null quando
    /// <see cref="LiveStatus"/> é Unknown.
    /// </summary>
    public DateTime? LiveStatusUpdatedAt { get; private set; }

    /// <summary>
    /// Etiquetas livres do local (até 8, ex.: "música ao vivo", "petiscos"),
    /// gravadas como JSON texto na coluna Tags. A busca pública casa o texto
    /// também nas etiquetas.
    /// </summary>
    public List<string> Tags { get; private set; } = [];
    public bool IsActive { get; private set; }

    /// <summary>Aprovação da administração; novo nasce Pending (invisível no público).</summary>
    public PlaceApprovalStatus ApprovalStatus { get; private set; }

    /// <summary>Motivo da recusa (ou da suspensão); null sem recusa/suspensão.</summary>
    public string? RejectionReason { get; private set; }

    /// <summary>Quando foi enviado (ou reenviado) para aprovação (UTC).</summary>
    public DateTime? SubmittedAtUtc { get; private set; }

    /// <summary>Quando a administração decidiu pela última vez (UTC).</summary>
    public DateTime? ReviewedAtUtc { get; private set; }

    /// <summary>No ar para o público: ativo e aprovado (selo "Local verificado").</summary>
    public bool IsPubliclyVisible => IsActive && ApprovalStatus == PlaceApprovalStatus.Approved;

    // ----- reservas de mesa/vaga -----
    // O dono liga/desliga e define a capacidade reservável por horário
    // (ver Reservation): no estacionamento são vagas reserváveis (cada
    // reserva consome o tamanho do grupo); no quiosque/bar são mesas
    // (cada reserva consome 1 mesa). Nasce desligado: local que nunca
    // mexeu nisso não aceita reserva.

    /// <summary>Capacidade reservável padrão de local novo (ou que nunca configurou).</summary>
    public const int DefaultReservationCapacity = 10;
    public const int MinReservationCapacity = 1;
    public const int MaxReservationCapacity = 200;

    /// <summary>Reservas ligadas neste local; false = visitante não pede reserva.</summary>
    public bool ReservationsEnabled { get; private set; }

    /// <summary>
    /// Capacidade reservável por intervalo sobreposto (1–200): vagas no
    /// estacionamento, mesas no quiosque/bar.
    /// </summary>
    public int ReservationCapacity { get; private set; } = DefaultReservationCapacity;

    /// <summary>Liga/desliga as reservas e define a capacidade (1–200).</summary>
    public void SetReservationSettings(bool enabled, int capacity)
    {
        if (capacity is < MinReservationCapacity or > MaxReservationCapacity)
            throw new DomainException(
                $"A capacidade de reservas deve ser de {MinReservationCapacity} " +
                $"a {MaxReservationCapacity}.");
        ReservationsEnabled = enabled;
        ReservationCapacity = capacity;
        UpdatedAt = DateTime.UtcNow;
    }

    // ----- agenda de verdade do estúdio de beleza -----
    // Só beautyStudio usa: serviço com duração + profissional + grade de
    // horários (ver StudioProfessional/StudioTimeBlock). Nasce desligada;
    // os padrões (passo 30, antecedência 60, confirmação automática)
    // valem para local que nunca configurou. A trava de plano (Pro) e a
    // regra "só estúdio" são da Application — aqui ficam as invariantes
    // de valor, para nenhum caminho gravar passo/antecedência inválidos.

    /// <summary>Passos de grade aceitos, em minutos.</summary>
    public static readonly IReadOnlyList<int> AllowedStudioSlotStepMinutes =
        [5, 10, 15, 20, 30, 60];
    public const int DefaultStudioSlotStepMinutes = 30;
    public const int DefaultStudioMinLeadMinutes = 60;
    public const int MinStudioMinLeadMinutes = 0;
    public const int MaxStudioMinLeadMinutes = 10080; // 7 dias

    /// <summary>Agenda de serviços ligada (só estúdio; exige também ReservationsEnabled).</summary>
    public bool StudioBookingEnabled { get; private set; }

    /// <summary>true = agendamento nasce confirmed; false = pending p/ o dono decidir.</summary>
    public bool StudioAutoConfirm { get; private set; } = true;

    /// <summary>Passo da grade de horários, em minutos (5/10/15/20/30/60).</summary>
    public int StudioSlotStepMinutes { get; private set; } =
        DefaultStudioSlotStepMinutes;

    /// <summary>Antecedência mínima do agendamento, em minutos (0–10080).</summary>
    public int StudioMinLeadMinutes { get; private set; } =
        DefaultStudioMinLeadMinutes;

    /// <summary>
    /// Aplica a configuração da agenda do estúdio já resolvida pela
    /// Application (campo omitido já virou o valor atual lá). Valida
    /// passo e antecedência; tipo/plano são conferidos antes.
    /// </summary>
    public void SetStudioBookingSettings(bool enabled, bool autoConfirm,
        int slotStepMinutes, int minLeadMinutes)
    {
        if (!AllowedStudioSlotStepMinutes.Contains(slotStepMinutes))
            throw new DomainException(
                "O passo da grade (slotStepMinutes) deve ser 5, 10, 15, 20, " +
                "30 ou 60 minutos.");
        if (minLeadMinutes is < MinStudioMinLeadMinutes
            or > MaxStudioMinLeadMinutes)
            throw new DomainException(
                $"A antecedência mínima (minLeadMinutes) deve ser de " +
                $"{MinStudioMinLeadMinutes} a {MaxStudioMinLeadMinutes} minutos.");
        StudioBookingEnabled = enabled;
        StudioAutoConfirm = autoConfirm;
        StudioSlotStepMinutes = slotStepMinutes;
        StudioMinLeadMinutes = minLeadMinutes;
        UpdatedAt = DateTime.UtcNow;
    }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public User? Owner { get; private set; }
    public PriceTable? PriceTable { get; private set; }
    public Availability? Availability { get; private set; }

    /// <summary>
    /// Horário estruturado da semana (0 ou 7 registros, um por dia).
    /// Sem registros = horário não informado. O campo texto livre
    /// <see cref="OpeningHours"/> é legado e não alimenta o "aberto agora".
    /// </summary>
    public ICollection<OpeningHour> WeeklyHours { get; private set; } = new List<OpeningHour>();

    /// <summary>
    /// Galeria de fotos (até 8, ordenadas por SortOrder; a primeira é a
    /// capa). <see cref="PhotoUrl"/> é sincronizado com a capa por
    /// <see cref="SyncCoverFromGallery"/> — cards e clientes antigos leem
    /// a capa dele sem precisar conhecer a galeria.
    /// </summary>
    public ICollection<ParkingLotPhoto> Photos { get; private set; } = new List<ParkingLotPhoto>();

    /// <summary>
    /// Categorias do cardápio (só quiosque/bar; estacionamento fica
    /// sempre vazio — a Application recusa as rotas de cardápio para
    /// ele). Ordenadas por SortOrder; cada categoria guarda seus itens.
    /// </summary>
    public ICollection<MenuCategory> MenuCategories { get; private set; } = new List<MenuCategory>();

    /// <summary>
    /// Câmeras do local (qualquer tipo; até 4, ordenadas por SortOrder).
    /// Públicas aparecem no detalhe público; privadas só o dono vê.
    /// </summary>
    public ICollection<PlaceCamera> Cameras { get; private set; } = new List<PlaceCamera>();

    /// <summary>
    /// Agenda de eventos do local (qualquer tipo; até 30, ativos e
    /// pausados). Os ativos alimentam a agenda pública de 14 dias.
    /// </summary>
    public ICollection<PlaceEvent> Events { get; private set; } = new List<PlaceEvent>();

    public static ParkingLot Create(Guid ownerId, PlaceType type, string name, string address,
        string? neighborhood, double latitude, double longitude, string? phone,
        string? whatsApp, string? openingHours)
    {
        Validate(name, address, latitude, longitude);
        return new ParkingLot(ownerId, type, name.Trim(), address.Trim(),
            TrimOrNull(neighborhood), latitude, longitude, TrimOrNull(phone),
            TrimOrNull(whatsApp), TrimOrNull(openingHours));
    }

    public void Update(string name, string address, string? neighborhood,
        double latitude, double longitude, string? phone, string? whatsApp,
        string? openingHours)
    {
        Validate(name, address, latitude, longitude);
        Name = name.Trim();
        Address = address.Trim();
        Neighborhood = TrimOrNull(neighborhood);
        Latitude = latitude;
        Longitude = longitude;
        Phone = TrimOrNull(phone);
        WhatsApp = TrimOrNull(whatsApp);
        OpeningHours = TrimOrNull(openingHours);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Define o CEP já normalizado ("00000-000"); null limpa. A
    /// normalização/validação da entrada do usuário é da Application —
    /// aqui só a invariante do formato gravado, para nenhum caminho
    /// gravar CEP fora do padrão.
    /// </summary>
    public void SetPostalCode(string? postalCode)
    {
        if (postalCode is not null &&
            (postalCode.Length != 9 || postalCode[5] != '-' ||
             !postalCode.Where((c, i) => i != 5).All(char.IsAsciiDigit)))
            throw new DomainException(
                "CEP inválido (postalCode): informe exatamente 8 dígitos, " +
                "com ou sem hífen (ex.: \"11010-010\" ou \"11010010\"), ou deixe vazio.");
        PostalCode = postalCode;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Define a foto de capa (URL pública gerada pelo upload).</summary>
    public void SetPhoto(string photoUrl)
    {
        PhotoUrl = photoUrl;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Substitui o conjunto de comodidades (None limpa todas).</summary>
    public void SetAmenities(Amenities amenities)
    {
        Amenities = amenities;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Tamanho máximo da descrição.</summary>
    public const int MaxDescriptionLength = 600;

    /// <summary>Máximo de etiquetas por local.</summary>
    public const int MaxTags = 8;

    /// <summary>Define a descrição (vazio/espaços limpa, virando null).</summary>
    public void SetDescription(string? description)
    {
        var trimmed = TrimOrNull(description);
        if (trimmed is { Length: > MaxDescriptionLength })
            throw new DomainException(
                $"Descrição deve ter no máximo {MaxDescriptionLength} caracteres.");
        Description = trimmed;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Define a faixa de preço (1–4; null limpa). Estacionamento não usa
    /// faixa: o valor é normalizado para null, venha o que vier.
    /// </summary>
    public void SetPriceLevel(int? priceLevel)
    {
        if (priceLevel is { } level && level is < 1 or > 4)
            throw new DomainException("Faixa de preço (priceLevel) deve ser de 1 a 4.");
        PriceLevel = Type == PlaceType.Parking ? null : priceLevel;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Informa o movimento ao vivo. Mudou de valor, o carimbo
    /// <see cref="LiveStatusUpdatedAt"/> vai para <paramref name="nowUtc"/>;
    /// voltou para Unknown, o carimbo limpa; repetiu o mesmo valor, o
    /// carimbo original fica (é de quando o dono informou aquilo).
    /// Estacionamento não usa movimento: normaliza para Unknown.
    /// </summary>
    public void SetLiveStatus(LiveStatus liveStatus, DateTime nowUtc)
    {
        var normalized = Type == PlaceType.Parking ? LiveStatus.Unknown : liveStatus;
        if (normalized != LiveStatus)
        {
            LiveStatus = normalized;
            LiveStatusUpdatedAt = normalized == LiveStatus.Unknown
                ? null
                : DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        }
        else if (normalized != LiveStatus.Unknown && LiveStatusUpdatedAt is null)
        {
            // Mesmo valor mas sem carimbo (dado antigo/manual): carimba agora.
            LiveStatusUpdatedAt = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        }
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Substitui as etiquetas (lista vazia limpa). A Application já entrega
    /// aparadas e sem duplicatas; aqui ficam as invariantes de tamanho.
    /// </summary>
    public void SetTags(IReadOnlyCollection<string> tags)
    {
        if (tags.Count > MaxTags)
            throw new DomainException($"No máximo {MaxTags} etiquetas (tags) por local.");
        Tags = tags.Select(tag => tag.Trim()).Where(tag => tag.Length > 0).ToList();
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Remove a foto de capa.</summary>
    public void ClearPhoto()
    {
        PhotoUrl = null;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Sincroniza <see cref="PhotoUrl"/> com a primeira foto da galeria
    /// (a capa); galeria vazia limpa a capa. Chamar depois de adicionar,
    /// remover ou reordenar fotos.
    /// </summary>
    public void SyncCoverFromGallery()
    {
        PhotoUrl = Photos
            .OrderBy(photo => photo.SortOrder)
            .Select(photo => photo.Url)
            .FirstOrDefault();
        UpdatedAt = DateTime.UtcNow;
    }

    public void AttachPriceTable(PriceTable priceTable)
    {
        if (priceTable.ParkingLotId != Id)
            throw new DomainException("Tabela de preços pertence a outro local.");
        PriceTable = priceTable;
    }

    public void AttachAvailability(Availability availability)
    {
        if (availability.ParkingLotId != Id)
            throw new DomainException("Disponibilidade pertence a outro local.");
        Availability = availability;
    }

    /// <summary>
    /// Substitui o horário da semana inteiro. Lista vazia = horário não
    /// informado. Lista preenchida precisa ter os 7 dias, sem repetir.
    /// </summary>
    public void SetWeeklyHours(IReadOnlyCollection<OpeningHour> weeklyHours)
    {
        if (weeklyHours.Count > 0)
        {
            if (weeklyHours.Count != 7 ||
                weeklyHours.Select(h => h.DayOfWeek).Distinct().Count() != 7)
                throw new DomainException(
                    "Horário de funcionamento deve trazer os 7 dias da semana, sem repetir dia.");

            if (weeklyHours.Any(h => h.ParkingLotId != Id))
                throw new DomainException("Horário pertence a outro local.");
        }

        if (weeklyHours.Count == 0)
        {
            WeeklyHours.Clear();
        }
        else if (WeeklyHours.Count == 0)
        {
            foreach (var hour in weeklyHours)
                WeeklyHours.Add(hour);
        }
        else
        {
            // Atualiza os registros existentes no lugar: apagar e recriar os
            // mesmos dias no mesmo SaveChanges esbarra no índice único
            // (ParkingLotId, DayOfWeek) antes de os deletes serem aplicados.
            foreach (var hour in weeklyHours)
            {
                var existing = WeeklyHours.First(h => h.DayOfWeek == hour.DayOfWeek);
                existing.Update(hour.OpensAt, hour.ClosesAt, hour.IsClosed, hour.Is24Hours);
            }
        }
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Dono reenvia o local recusado para análise (volta a Pending).</summary>
    public void SubmitForReview(DateTime nowUtc)
    {
        if (ApprovalStatus != PlaceApprovalStatus.Rejected)
            throw new DomainException(
                "Só um local recusado pode ser reenviado para análise.");
        ApprovalStatus = PlaceApprovalStatus.Pending;
        RejectionReason = null;
        SubmittedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        ReviewedAtUtc = null;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Administração aprova: entra no ar com selo de verificado.</summary>
    public void Approve(DateTime nowUtc)
    {
        ApprovalStatus = PlaceApprovalStatus.Approved;
        RejectionReason = null;
        ReviewedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Administração recusa com motivo (dono corrige e reenvia).</summary>
    public void Reject(string reason, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Informe o motivo da recusa.");
        ApprovalStatus = PlaceApprovalStatus.Rejected;
        RejectionReason = reason.Trim();
        ReviewedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Administração suspende um local aprovado (some do público).</summary>
    public void Suspend(string? reason, DateTime nowUtc)
    {
        if (ApprovalStatus != PlaceApprovalStatus.Approved)
            throw new DomainException("Só um local aprovado pode ser suspenso.");
        ApprovalStatus = PlaceApprovalStatus.Suspended;
        RejectionReason = TrimOrNull(reason);
        ReviewedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Administração reativa um local suspenso (volta ao ar).</summary>
    public void Reactivate(DateTime nowUtc)
    {
        if (ApprovalStatus != PlaceApprovalStatus.Suspended)
            throw new DomainException("Só um local suspenso pode ser reativado.");
        ApprovalStatus = PlaceApprovalStatus.Approved;
        RejectionReason = null;
        ReviewedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Seed de demonstração: exemplos nascem aprovados (são fictícios e
    /// precisam aparecer na busca para testar). Idempotente.
    /// </summary>
    /// <summary>
    /// Transfere o local para outra conta dona. Só muda o dono:
    /// status de aprovação, dados, galeria, cardápio, reservas e
    /// pedidos acompanham o local intactos.
    /// </summary>
    public void TransferTo(Guid newOwnerId, DateTime nowUtc)
    {
        OwnerId = newOwnerId;
        Owner = null;
        UpdatedAt = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    public void ApproveAsDemoSeed()
    {
        if (ApprovalStatus == PlaceApprovalStatus.Approved) return;
        ApprovalStatus = PlaceApprovalStatus.Approved;
        RejectionReason = null;
        ReviewedAtUtc ??= DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Exclusão lógica: o registro sai das listagens, mas o histórico fica.</summary>
    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }

    private static void Validate(string name, string address, double latitude, double longitude)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Nome do local é obrigatório.");
        if (string.IsNullOrWhiteSpace(address))
            throw new DomainException("Endereço é obrigatório.");
        if (latitude is < -90 or > 90)
            throw new DomainException("Latitude deve estar entre -90 e 90.");
        if (longitude is < -180 or > 180)
            throw new DomainException("Longitude deve estar entre -180 e 180.");
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
