namespace Parking.Application.Dtos;

/// <summary>
/// Dados da solicitação de acesso de dono de estabelecimento: no cadastro
/// (POST /auth/register com accountType "owner", campo ownerRequest) e no
/// pedido posterior do visitante/recusado (POST /me/owner-request).
/// Validação no servidor (400 { error } em português): nome do
/// estabelecimento de 2 a 120 caracteres, cidade de 2 a 80, telefone de 8
/// a 20 caracteres e placeType "parking", "beachKiosk", "bar",
/// "pizzeria", "cafe", "beautyStudio", "iceCreamShop", "bakery", "perfumery" ou
/// "steakhouse". Campos
/// anuláveis de propósito: quem valida e monta a mensagem é o serviço,
/// não o model binding.
/// </summary>
public record OwnerRequestRequest(
    string? EstablishmentName,
    string? PlaceType,
    string? City,
    string? Phone);

/// <summary>
/// Última solicitação de acesso de dono da conta, como gravada. Vem null
/// quando a conta nunca pediu (visitante "none", ou dono aprovado pelo
/// grandfather/seed sem solicitação). <paramref name="RejectionReason"/>
/// só vem preenchido quando recusada; <paramref name="ReviewedAtUtc"/> é
/// quando a administração decidiu (null enquanto pending).
/// </summary>
public record OwnerRequestResponse(
    string? EstablishmentName,
    string? PlaceType,
    string? City,
    string? Phone,
    string? RejectionReason,
    DateTime? RequestedAtUtc,
    DateTime? ReviewedAtUtc);

/// <summary>
/// Perfil da conta logada (GET /me e resposta do PATCH /me e do
/// POST /me/owner-request). A mesma conta serve para visitante e dono de
/// local: <paramref name="PlacesCount"/> é quantos locais a conta tem
/// cadastrados (incluindo desativados — eles continuam existindo e contam
/// na exclusão de conta). <paramref name="OwnerAccessStatus"/> é "none"
/// (visitante), "pending", "approved" ou "rejected";
/// <paramref name="CanCreatePlaces"/> é true quando approved ou conta
/// administradora. O e-mail só aparece aqui e na exportação, sempre para a
/// própria conta; nenhum DTO público carrega e-mail.
///
/// Plano da conta: <paramref name="Plan"/> é o código EFETIVO
/// ("essential"/"plus"/"pro"/"multi" — validade vencida já cai para
/// "essential" aqui; conta administradora vem "multi"),
/// <paramref name="PlanExpiresAtUtc"/> é a validade gravada (null =
/// sem prazo; para admin vem null) e
/// <paramref name="PlanFeatures"/> são os recursos liberados pelo
/// plano efetivo (admin = tudo true) — é o que o front usa para os
/// cadeados, enquanto <paramref name="Plan"/> é o que ele exibe. A
/// trava de verdade é no servidor (403 ao criar/editar/ativar
/// recurso sem plano). Na exportação de dados o perfil vai junto, com
/// plano, validade e recursos. <paramref name="AvatarUrl"/> é a foto
/// de perfil (POST/DELETE /me/avatar, que devolvem este perfil
/// atualizado); null = sem foto. Na exportação vai junto no perfil.
/// </summary>
public record ProfileResponse(
    Guid Id,
    string Name,
    string Email,
    DateTime CreatedAt,
    int PlacesCount,
    bool IsAdmin = false,
    string OwnerAccessStatus = "none",
    bool CanCreatePlaces = false,
    OwnerRequestResponse? OwnerRequest = null,
    string Plan = "essential",
    DateTime? PlanExpiresAtUtc = null,
    PlanFeaturesResponse? PlanFeatures = null,
    string? AvatarUrl = null);

/// <summary>
/// Trocar o nome de exibição (PATCH /me): 2 a 120 caracteres depois de
/// aparar espaços. O e-mail não muda por esta rota.
/// </summary>
public record UpdateProfileRequest(string? Name);

/// <summary>
/// Trocar a senha logado (POST /me/change-password): confere a senha atual
/// (errada é 400), a nova segue a política do cadastro (8 a 100
/// caracteres) e links de recuperação pendentes são invalidados. Tokens
/// JWT já emitidos continuam válidos até vencer (são stateless).
/// </summary>
public record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

/// <summary>
/// Excluir a conta de verdade (DELETE /me): exige a senha atual (errada é
/// 400). Se a conta tiver locais cadastrados e
/// <paramref name="ConfirmDeletePlaces"/> não vier true, responde 409 com
/// <c>{ error, placesCount }</c> orientando — nada é apagado. Com true (ou
/// sem locais), apaga a conta e tudo que é dela; ver a seção "Conta do
/// visitante" do README para o destino de favoritos, cupons, avaliações e
/// locais.
/// </summary>
public record DeleteAccountRequest(string? Password, bool? ConfirmDeletePlaces);

/// <summary>
/// Um local favoritado na conta (GET /me/favorites e respostas de
/// PUT/merge): só o id e quando foi favoritado — os cards vêm do endpoint
/// público by-ids, como nos favoritos do aparelho. Lista em ordem de
/// favorito mais recente primeiro.
/// </summary>
public record FavoriteResponse(Guid ParkingLotId, DateTime CreatedAt);

/// <summary>
/// Fundir os favoritos do aparelho na conta (POST /me/favorites/merge),
/// tipicamente logo depois do login: máximo de 200 ids por chamada (acima
/// disso, 400), repetidos e já favoritados não duplicam, ids de locais
/// que não existem são ignorados em silêncio e local inativo é aceito (a
/// linha fica; o card só volta quando o local reativar). Devolve a lista
/// final completa.
/// </summary>
public record MergeFavoritesRequest(IReadOnlyList<Guid>? ParkingLotIds);

/// <summary>
/// Fundir o aparelho na conta (POST /me/coupons/merge e
/// POST /me/reviews/merge), tipicamente logo depois do login:
/// <paramref name="DeviceToken"/> é o mesmo token aleatório que o front
/// guarda no aparelho (o servidor só conhece o hash SHA-256 dele). Só
/// vincula registros ainda sem dono ou já da própria conta — nunca rouba
/// de outra conta. Devolve a lista final da conta (cupons ou avaliações,
/// conforme a rota).
/// </summary>
public record MergeDeviceRequest(string? DeviceToken);

/// <summary>
/// Avaliação da própria conta (GET /me/reviews, PATCH /me/reviews/{id}):
/// os mesmos campos da avaliação pública, mais o nome do local para a tela
/// "minhas avaliações". <paramref name="IsHidden"/> true = o dono do local
/// ocultou na moderação (some do público, mas continua aqui).
/// <paramref name="AuthorAvatarUrl"/> é a foto de perfil da própria
/// conta (null = sem foto), igual ao authorAvatarUrl público.
/// </summary>
public record MyReviewResponse(
    Guid Id,
    Guid ParkingLotId,
    string PlaceName,
    int Rating,
    string AuthorName,
    string? Comment,
    string? OwnerResponse,
    DateTime? OwnerRespondedAtUtc,
    bool IsHidden,
    bool IsEdited,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    string? AuthorAvatarUrl = null);

/// <summary>
/// Editar a própria avaliação (PATCH /me/reviews/{id}): campo omitido/null
/// não mexe; <paramref name="Comment"/> vazio ("") limpa o comentário.
/// Nota de 1 a 5, nome de 2 a 40, comentário até 500. Avaliação de outra
/// conta (ou anônima) responde 404, sem confirmar que existe.
/// </summary>
public record UpdateMyReviewRequest(int? Rating, string? AuthorName, string? Comment);

/// <summary>Favorito na exportação de dados: id, nome do local e quando favoritou.</summary>
public record ExportFavoriteResponse(Guid ParkingLotId, string PlaceName, DateTime CreatedAt);

/// <summary>
/// Local próprio na exportação (resumo): o cadastro completo continua na
/// área do dono (GET /parking-lots); aqui vai o essencial para a pessoa
/// levar os dados dela. <paramref name="Type"/> é o código do tipo do local.
/// </summary>
public record ExportPlaceResponse(
    Guid Id,
    string Name,
    string Type,
    string Address,
    string? Neighborhood,
    string? PostalCode,
    bool IsActive,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>
/// Uma assinatura de avisos push na exportação: só metadados para a
/// pessoa reconhecer o aparelho (user-agent resumido e datas). Endpoint
/// e chaves (p256dh/auth) NÃO vão na exportação: são credencial de
/// entrega do canal push, sem utilidade fora dele e sensíveis demais
/// para um arquivo que a pessoa baixa e guarda.
/// </summary>
public record ExportPushSubscriptionResponse(
    string? UserAgent,
    DateTime CreatedAtUtc,
    DateTime LastUsedAtUtc);

/// <summary>Assinaturas push da conta na exportação: contagem + metadados (sem endpoint/chaves).</summary>
public record ExportPushSubscriptionsResponse(
    int Count,
    IReadOnlyList<ExportPushSubscriptionResponse> Items);

/// <summary>
/// Exportação dos dados da conta (GET /me/export): perfil (com plano,
/// validade, recursos liberados e avatarUrl da foto de perfil), favoritos,
/// cupons vinculados, avaliações próprias, locais próprios (resumo), as
/// preferências da central de alertas, os pontos de fidelidade (saldo +
/// histórico completo), as reservas da conta e as assinaturas de avisos
/// push (só contagem/metadados) — só da própria conta, num JSON só
/// para baixar/guardar. Cupons e avaliações anônimos (só do aparelho,
/// nunca vinculados) não entram: sem vínculo, o servidor não sabe que
/// são da pessoa. Os avisos em si não entram (são recados gerados pelo
/// servidor, com retenção própria); as preferências são escolha da
/// pessoa, então vão junto.
/// </summary>
public record AccountExportResponse(
    DateTime ExportedAt,
    ProfileResponse Profile,
    IReadOnlyList<ExportFavoriteResponse> Favorites,
    IReadOnlyList<CouponClaimResponse> Coupons,
    IReadOnlyList<MyReviewResponse> Reviews,
    IReadOnlyList<ExportPlaceResponse> Places,
    NotificationPreferencesResponse? NotificationPreferences = null,
    PointsExportResponse? Points = null,
    /// <summary>Reservas da conta, no mesmo formato de /me/reservations.</summary>
    IReadOnlyList<ReservationResponse>? Reservations = null,
    /// <summary>Assinaturas push: contagem e metadados, sem endpoint/chaves.</summary>
    ExportPushSubscriptionsResponse? PushSubscriptions = null);
