namespace Parking.Application.Dtos;

/// <summary>
/// Visão geral do painel da administração (GET /admin-api/summary).
/// <paramref name="PendingOwnerRequests"/> é quantas solicitações de
/// acesso de dono aguardam análise.
/// <paramref name="TotalPointsInCirculation"/> é a soma dos saldos de
/// pontos de fidelidade de todas as contas (earn − spend do livro-razão).
/// <paramref name="PendingReservations"/> é quantos pedidos de reserva
/// aguardam decisão dos donos (pendentes não expiradas).
/// </summary>
public record AdminSummaryResponse(
    int Users,
    AdminPlacesByStatusResponse PlacesByStatus,
    int CouponsClaimed,
    int CouponsRedeemed,
    int PendingOwnerRequests = 0,
    long TotalPointsInCirculation = 0,
    int PendingReservations = 0);

public record AdminPlacesByStatusResponse(
    int Pending, int Approved, int Rejected, int Suspended);

/// <summary>Dono de um local na visão da administração (AvatarUrl = foto de perfil, null sem foto).</summary>
public record AdminPlaceOwnerResponse(
    Guid Id, string Name, string Email, bool IsBlocked,
    string? AvatarUrl = null);

/// <summary>
/// Local na visão da administração (lista e detalhe de /admin-api/places):
/// o DTO completo do dono + quem é o dono, para a prévia da decisão.
/// </summary>
public record AdminPlaceResponse(
    ParkingLotResponse Place,
    AdminPlaceOwnerResponse Owner)
{
    // Campos achatados que o front lê direto no objeto do local.
    public Guid Id => Place.Id;
    public string Name => Place.Name;
    public string Type => Place.Type;
    public string ApprovalStatus => Place.ApprovalStatus;
    public string? RejectionReason => Place.RejectionReason;
    public DateTime? SubmittedAtUtc => Place.SubmittedAtUtc;
    public DateTime? ReviewedAtUtc => Place.ReviewedAtUtc;
    public bool IsVerified => Place.IsVerified;
    public bool IsActive => Place.IsActive;
    public string Address => Place.Address;
    public string? Neighborhood => Place.Neighborhood;
    public string? PostalCode => Place.PostalCode;
    public double Latitude => Place.Latitude;
    public double Longitude => Place.Longitude;
    public string? Phone => Place.Phone;
    public string? WhatsApp => Place.WhatsApp;
    public string? OpeningHours => Place.OpeningHours;
    public IReadOnlyList<OpeningHourResponse> WeeklyHours => Place.WeeklyHours;
    public string? PhotoUrl => Place.PhotoUrl;
    public IReadOnlyList<ParkingLotPhotoResponse> Photos => Place.Photos;
    public int PhotoCount => Place.PhotoCount;
    public IReadOnlyList<string> Amenities => Place.Amenities;
    public string? Description => Place.Description;
    public int? PriceLevel => Place.PriceLevel;
    public string LiveStatus => Place.LiveStatus;
    public IReadOnlyList<string> Tags => Place.Tags;
    public PriceTableResponse PriceTable => Place.PriceTable;
    public AvailabilityResponse Availability => Place.Availability;
    public double? AverageRating => Place.AverageRating;
    public int ReviewCount => Place.ReviewCount;
    public bool HasMenu => Place.HasMenu;
    public int MenuItemCount => Place.MenuItemCount;
    public bool HasLiveCamera => Place.HasLiveCamera;
    public int LiveCameraCount => Place.LiveCameraCount;
    public bool HasCoupon => Place.HasCoupon;
    public int CouponCount => Place.CouponCount;
    public bool ReservationsEnabled => Place.ReservationsEnabled;
    public int ReservationCapacity => Place.ReservationCapacity;
    public int PendingReservationsCount => Place.PendingReservationsCount;
    public Guid OwnerId => Owner.Id;
    public string OwnerName => Owner.Name;
    public string OwnerEmail => Owner.Email;
    public string? OwnerAvatarUrl => Owner.AvatarUrl;
    public DateTime CreatedAt => Place.CreatedAt;
    public DateTime UpdatedAt => Place.UpdatedAt;
}

/// <summary>Motivo da decisão (reject exige; suspend aceita vazio/null).</summary>
public record AdminReasonRequest(string? Reason);

/// <summary>
/// Resultado da aprovação em massa (POST /admin-api/places/approve-all e
/// POST /admin-api/owner-requests/approve-all): quantos itens pending
/// foram aprovados nesta chamada (teto de 200, os mais antigos
/// primeiro), quantos falharam individualmente e continuam na fila e
/// quantos ainda aguardam aprovação ao fim da chamada (inclui os que
/// falharam e os que ficaram além do teto). Fila vazia não é erro:
/// contadores zerados e a mensagem dizendo que não há nada aguardando.
/// <paramref name="Message"/> é o resumo em português para o painel
/// mostrar direto.
/// </summary>
public record AdminApproveAllResponse(
    int ApprovedCount,
    int FailedCount,
    int RemainingCount,
    string Message);

/// <summary>
/// Usuário na visão da administração (GET /admin-api/users e resposta
/// do PUT /admin-api/users/{id}/plan).
/// OwnerAccessStatus é "none", "pending", "approved" ou "rejected".
/// CouponsClaimedCount/ReviewsCount alimentam o resumo da confirmação
/// de exclusão (o que vai embora junto com a conta).
/// <paramref name="Plan"/>/<paramref name="PlanExpiresAtUtc"/> são o
/// plano GRAVADO e a validade dele (o que a administração atribuiu —
/// validade vencida aparece aqui como está, para dar para renovar; o
/// plano efetivo, com vencido caindo para essential, é o do perfil
/// da própria conta). <paramref name="AvatarUrl"/> é a foto de perfil
/// da conta (null = sem foto).
/// </summary>
public record AdminUserResponse(
    Guid Id,
    string Name,
    string Email,
    bool IsAdmin,
    bool IsBlocked,
    int PlacesCount,
    DateTime CreatedAt,
    string OwnerAccessStatus = "none",
    int CouponsClaimedCount = 0,
    int ReviewsCount = 0,
    string Plan = "essential",
    DateTime? PlanExpiresAtUtc = null,
    string? AvatarUrl = null);

/// <summary>
/// Confirmação da exclusão de conta pela administração
/// (POST /admin-api/users/{id}/delete): o admin digita o e-mail da
/// conta a excluir e o servidor confere (sem diferenciar maiúsculas)
/// antes de apagar qualquer coisa.
/// </summary>
public record AdminDeleteUserRequest(string? ConfirmEmail);

/// <summary>
/// Solicitação de acesso de dono na visão da administração
/// (GET /admin-api/owner-requests e respostas de approve/reject): quem
/// pediu + os dados do estabelecimento pretendido. Só entra na lista quem
/// de fato solicitou — dono aprovado pelo grandfather/seed, sem
/// solicitação, não aparece.
/// </summary>
public record AdminOwnerRequestResponse(
    Guid UserId,
    string Name,
    string Email,
    bool IsBlocked,
    string OwnerAccessStatus,
    string? EstablishmentName,
    string? PlaceType,
    string? City,
    string? Phone,
    string? RejectionReason,
    DateTime? RequestedAtUtc,
    DateTime? ReviewedAtUtc,
    DateTime CreatedAt,
    /// <summary>Foto de perfil de quem pediu (null = sem foto).</summary>
    string? AvatarUrl = null);

/// <summary>
/// Link de redefinição de senha gerado pela administração
/// (POST /admin-api/users/{id}/password-reset-link): uso único, expira
/// em 1 hora, só o hash fica no banco. O admin copia o link do painel e
/// entrega à pessoa por um canal dela (ex.: WhatsApp) — a página pública
/// /redefinir-senha aceita o token. A senha atual nunca é mostrada
/// (não existe em texto puro).
/// </summary>
public record AdminPasswordResetLinkResponse(
    string ResetUrl,
    DateTime ExpiresAtUtc,
    string UserName,
    string UserEmail);

public record AdminPaymentRequest(string? Plan, decimal Amount, string? Method,
    string? Status, DateTime? DueAtUtc, DateTime? PaidAtUtc, int? Months,
    string? Reference, string? Notes);
public record AdminMarkPaymentPaidRequest(DateTime? PaidAtUtc, int? Months);
public record AdminPaymentResponse(Guid Id, Guid UserId, string UserName, string UserEmail,
    string Plan, decimal Amount, string Method, string Status, DateTime DueAtUtc,
    DateTime? PaidAtUtc, int Months, string? Reference, string? Notes,
    DateTime CreatedAtUtc);
public record AdminPaymentClientResponse(Guid UserId, string Name, string Email,
    string? AvatarUrl, string Plan, DateTime? PlanExpiresAtUtc, string PaymentStatus,
    decimal? LastAmount, DateTime? LastPaidAtUtc, DateTime? NextDueAtUtc, int PlacesCount);
public record AdminPaymentsOverviewResponse(int PaidClients, int PendingClients,
    int OverdueClients, decimal ReceivedThisMonth, decimal PendingAmount,
    IReadOnlyList<AdminPaymentClientResponse> Clients,
    IReadOnlyList<AdminPaymentResponse> Payments);
