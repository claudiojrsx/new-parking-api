using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Aviso da central de alertas da Maré, sempre de uma conta só (isolamento
/// total: aviso de outro usuário é 404 na API). O servidor é a fonte —
/// nenhum aviso nasce de pedido do front; cada tipo é gerado no fluxo que
/// o provoca (campanha nova, cupom vencendo, movimento/vagas, decisões da
/// administração) e respeita as preferências da conta (ver User).
///
/// <see cref="Type"/> e <see cref="Category"/> são os códigos de texto da
/// API: type em "couponNew", "couponExpiring", "placeQuiet",
/// "spotsAvailable", "ownerRequestApproved", "ownerRequestRejected",
/// "placeApproved", "placeRejected", "placeSuspended", "placeEventNew",
/// "pointsEarned", "reservationNew", "reservationCancelledByVisitor",
/// "reservationConfirmed", "reservationRejected",
/// "reservationCancelledByOwner", "adminOwnerRequest" ou
/// "adminPlacePending"; category em
/// "coupons", "movement", "decisions", "events", "points",
/// "reservations" ou "admin" (é a categoria que a preferência
/// da conta liga/desliga; "admin" só nasce para conta
/// administradora, Admin:Emails no servidor).
///
/// <see cref="DedupeKey"/> é a chave de idempotência dos avisos que só
/// podem existir uma vez por conta (cupom novo por campanha, cupom
/// vencendo por claim): índice único filtrado (UserId, DedupeKey) no
/// banco garante que reativar campanha ou listar avisos de novo nunca
/// duplica. Avisos de movimento/decisão não usam chave — o anti-spam de
/// movimento é por janela de tempo na geração.
/// </summary>
public class UserNotification
{
    private UserNotification() { } // EF Core

    private UserNotification(Guid userId, string type, string category,
        string title, string body, string linkUrl, Guid? placeId,
        string? dedupeKey, DateTime createdAtUtc)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Type = type;
        Category = category;
        Title = title;
        Body = body;
        LinkUrl = linkUrl;
        PlaceId = placeId;
        DedupeKey = dedupeKey;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }

    /// <summary>Código do tipo do aviso (ver resumo da classe).</summary>
    public string Type { get; private set; } = string.Empty;

    /// <summary>"coupons", "movement", "decisions", "events", "points", "reservations" ou "admin" — casa com a preferência da conta.</summary>
    public string Category { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;

    /// <summary>Rota relativa do front (ex.: "/local/{id}", "/meus-cupons").</summary>
    public string LinkUrl { get; private set; } = string.Empty;

    /// <summary>Local relacionado, quando há; null em decisões de conta.</summary>
    public Guid? PlaceId { get; private set; }

    /// <summary>Chave de dedupe por conta; null nos tipos sem dedupe.</summary>
    public string? DedupeKey { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>Quando a conta leu (UTC); null = não lido.</summary>
    public DateTime? ReadAtUtc { get; private set; }

    public User? User { get; private set; }
    public ParkingLot? Place { get; private set; }

    public const int MaxTypeLength = 40;
    public const int MaxCategoryLength = 20;
    public const int MaxTitleLength = 200;
    public const int MaxBodyLength = 1000;
    public const int MaxLinkUrlLength = 200;
    public const int MaxDedupeKeyLength = 120;

    public static UserNotification Create(Guid userId, string type, string category,
        string title, string body, string linkUrl, Guid? placeId,
        string? dedupeKey, DateTime createdAtUtc)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        if (string.IsNullOrWhiteSpace(type) || type.Length > MaxTypeLength)
            throw new DomainException("Tipo do aviso inválido.");
        if (string.IsNullOrWhiteSpace(category) || category.Length > MaxCategoryLength)
            throw new DomainException("Categoria do aviso inválida.");
        if (string.IsNullOrWhiteSpace(title) || title.Length > MaxTitleLength)
            throw new DomainException("Título do aviso inválido.");
        if (string.IsNullOrWhiteSpace(body) || body.Length > MaxBodyLength)
            throw new DomainException("Texto do aviso inválido.");
        if (string.IsNullOrWhiteSpace(linkUrl) || linkUrl.Length > MaxLinkUrlLength
            || !linkUrl.StartsWith('/'))
            throw new DomainException("Link do aviso inválido.");
        if (dedupeKey is { Length: > MaxDedupeKeyLength })
            throw new DomainException("Chave de dedupe do aviso inválida.");

        return new UserNotification(userId, type, category, title.Trim(), body.Trim(),
            linkUrl, placeId, dedupeKey,
            DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc));
    }

    /// <summary>Marca como lido; já lido mantém o carimbo original (idempotente).</summary>
    public void MarkRead(DateTime nowUtc) =>
        ReadAtUtc ??= DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
}
