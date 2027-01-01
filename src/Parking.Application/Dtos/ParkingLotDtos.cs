using System.ComponentModel.DataAnnotations;

namespace Parking.Application.Dtos;

/// <summary>
/// Tabela de preços de um estacionamento. Sem anotações de faixa de
/// propósito: outro tipo pode enviar a tabela e ela é ignorada, então a
/// validação (0 a 100000) é manual no serviço, só para estacionamento, no
/// formato de erro da API (<c>{ "error": "..." }</c>).
/// </summary>
public record PriceTableRequest(
    decimal FirstHour,
    decimal AdditionalHour,
    decimal? DailyRate,
    decimal? MonthlyRate);

/// <summary>
/// Horário de um dia da semana. <paramref name="DayOfWeek"/> segue o enum do
/// .NET (0 = domingo … 6 = sábado). Três formas exclusivas: fechado
/// (<paramref name="IsClosed"/>) , 24 horas (<paramref name="Is24Hours"/>)
/// ou personalizado com <paramref name="OpensAt"/>/<paramref name="ClosesAt"/>
/// no formato "HH:mm" — fechar antes de abrir é virada de madrugada
/// (ex.: abre 18:00, fecha 02:00).
/// </summary>
public record OpeningHourRequest(
    [Range(0, 6)] int DayOfWeek,
    string? OpensAt,
    string? ClosesAt,
    bool IsClosed,
    bool Is24Hours);

/// <summary>Horário de um dia da semana, como devolvido nas respostas.</summary>
public record OpeningHourResponse(
    int DayOfWeek,
    string? OpensAt,
    string? ClosesAt,
    bool IsClosed,
    bool Is24Hours);

/// <summary>
/// Payload de criação e de edição (PUT) de um local — estacionamento,
/// quiosque de praia, bar, pizzaria, café, estúdio de beleza, sorveteria,
/// padaria, perfumaria ou churrascaria
/// (<paramref name="Type"/>). As rotas mantêm o
/// nome histórico <c>/parking-lots</c> para todos os tipos.
///
/// Regras por tipo:
/// - <c>parking</c> (padrão): usa <paramref name="PriceTable"/> (obrigatória)
///   e vagas (<paramref name="TotalSpots"/>/<paramref name="AvailableSpots"/>);
///   <paramref name="PriceLevel"/> e <paramref name="LiveStatus"/> são
///   normalizados para null/"unknown".
/// - demais tipos: usam <paramref name="PriceLevel"/> (1–4) e
///   <paramref name="LiveStatus"/>; tabela de preços e vagas podem vir
///   omitidas/null e, se vierem, são ignoradas.
///
/// Na edição, campo novo omitido/null preserva o salvo; as formas de limpar
/// são: <paramref name="Description"/> "" (ou só espaços),
/// <paramref name="Tags"/> [], <paramref name="PriceLevel"/> 0 e
/// <paramref name="LiveStatus"/> "unknown". Exceção:
/// <paramref name="PostalCode"/> é campo escalar do formulário completo —
/// na edição, omitido/null/vazio <b>limpa</b> o CEP salvo. O tipo é
/// imutável: editar com <paramref name="Type"/> diferente do salvo
/// retorna 400.
/// </summary>
public record UpsertParkingLotRequest(
    [Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, StringLength(250)] string Address,
    [StringLength(80)] string? Neighborhood,
    /// <summary>
    /// CEP do local (opcional): aceita com ou sem hífen ("11010-010" ou
    /// "11010010"); a API remove os não-dígitos, exige exatamente 8
    /// dígitos e grava/devolve normalizado "00000-000". Sem anotação de
    /// tamanho de propósito: a validação é no serviço, para o erro ser
    /// sempre 400 { "error": "..." } em português. Na criação,
    /// omitido/null/vazio = sem CEP; na edição, omitido/null/vazio limpa
    /// o CEP salvo (formulário completo). Valor informado com outro
    /// número de dígitos é 400.
    /// </summary>
    string? PostalCode,
    [Range(-90, 90)] double Latitude,
    [Range(-180, 180)] double Longitude,
    [StringLength(20)] string? Phone,
    [StringLength(20)] string? WhatsApp,
    /// <summary>
    /// Texto livre legado (ex.: "Seg a sáb, 7h às 22h"). Não alimenta o
    /// "aberto agora" — quem manda é <paramref name="WeeklyHours"/>. Na
    /// edição, omitir/null preserva o texto atual.
    /// </summary>
    [StringLength(120)] string? OpeningHours,
    /// <summary>
    /// Horário estruturado da semana: null = não mexe (na criação, sem
    /// horário); lista vazia = remove o horário; lista com os 7 dias =
    /// substitui a semana inteira.
    /// </summary>
    List<OpeningHourRequest>? WeeklyHours,
    /// <summary>
    /// Comodidades pelos códigos da API, conforme o tipo do local:
    /// parking = covered, cameras, valet, motorcycles, evCharging,
    /// accessible, pix, creditCard; beachKiosk = beachService, showers,
    /// wifi, liveMusic, outdoorArea, petFriendly, kidsArea, accessible,
    /// pix, creditCard; bar = wifi, liveMusic, outdoorArea, petFriendly,
    /// kidsArea, tvSports, accessible, pix, creditCard; pizzeria =
    /// delivery, allYouCanEat, woodFiredOven, wifi, outdoorArea,
    /// petFriendly, kidsArea, accessible, pix, creditCard; cafe = wifi,
    /// remoteWork, petFriendly, outdoorArea, kidsArea, accessible, pix,
    /// creditCard; beautyStudio = onlineBooking, onSiteParking,
    /// accessible, wifi, pix, creditCard; iceCreamShop = selfService,
    /// acai, delivery, outdoorArea, petFriendly, kidsArea, accessible,
    /// wifi, pix, creditCard; bakery = breakfast, customOrders, delivery,
    /// wifi, outdoorArea, petFriendly, kidsArea, accessible, pix,
    /// creditCard; perfumery = samples, giftWrap, customOrders,
    /// accessible, wifi, pix, creditCard (sem delivery); steakhouse =
    /// allYouCanEat, saladBar, airConditioning, outdoorArea,
    /// onSiteParking, accessible, wifi, liveMusic, petFriendly, kidsArea,
    /// pix, creditCard. Na criação,
    /// null/vazio = nenhuma. Na edição, null = não mexe; lista vazia limpa;
    /// lista preenchida substitui o conjunto. Código desconhecido ou
    /// incompatível com o tipo é 400 nomeando o código.
    /// </summary>
    List<string>? Amenities,
    /// <summary>
    /// Tabela de preços: obrigatória para estacionamento; para os
    /// demais tipos pode vir omitida/null e é ignorada se vier.
    /// </summary>
    PriceTableRequest? PriceTable,
    /// <summary>
    /// Total de vagas (estacionamento). Omitido/null na criação assume 0;
    /// na edição preserva o total salvo. Ignorado para os demais tipos.
    /// </summary>
    int? TotalSpots,
    /// <summary>Se não informado na criação, assume o total de vagas. Ignorado para os demais tipos.</summary>
    int? AvailableSpots,
    /// <summary>
    /// Tipo do local: "parking", "beachKiosk", "bar", "pizzeria",
    /// "cafe", "beautyStudio", "iceCreamShop", "bakery", "perfumery" ou "steakhouse". Omitido/null na
    /// criação assume "parking". Imutável: na edição, omitido ou igual ao
    /// salvo é ok; diferente retorna 400.
    /// </summary>
    string? Type = null,
    /// <summary>
    /// Descrição livre (até 600 caracteres). Na criação, omitido/null =
    /// sem descrição. Na edição, omitido/null preserva; "" limpa.
    /// </summary>
    string? Description = null,
    /// <summary>
    /// Faixa de preço dos demais tipos: 1 (mais barato) a 4 (mais caro).
    /// Na edição, omitido/null preserva e 0 limpa. Estacionamento ignora
    /// (sempre null na resposta). Fora de 0–4 é 400.
    /// </summary>
    int? PriceLevel = null,
    /// <summary>
    /// Movimento ao vivo dos demais tipos: "unknown", "quiet", "moderate"
    /// ou "busy". Na edição, omitido/null preserva; "unknown" limpa o
    /// movimento e o carimbo de horário. Estacionamento ignora (sempre
    /// "unknown"). Valor inválido é 400.
    /// </summary>
    string? LiveStatus = null,
    /// <summary>
    /// Etiquetas livres (máx. 8; cada uma de 2 a 30 caracteres após
    /// aparar; duplicatas sem diferenciar caixa/acentos são removidas
    /// mantendo a primeira grafia). Na edição, omitido/null preserva;
    /// lista vazia limpa.
    /// </summary>
    List<string>? Tags = null);

public record UpdateAvailabilityRequest([Range(0, 100000)] int AvailableSpots);

/// <summary>
/// Movimento ao vivo de um local que não é estacionamento (PATCH /parking-lots/{id}/live-status):
/// "quiet", "moderate", "busy" ou "unknown" (limpa o movimento e o carimbo).
/// </summary>
public record UpdateLiveStatusRequest(string? LiveStatus);

/// <summary>Uma foto da galeria, na ordem de exibição (a primeira é a capa).</summary>
public record ParkingLotPhotoResponse(
    Guid Id,
    /// <summary>URL pública da foto: relativa (/uploads/...) no storage
    /// Local, absoluta do bucket no storage S3.</summary>
    string Url,
    int SortOrder);

/// <summary>
/// Nova ordem da galeria: ids de TODAS as fotos do local, na ordem
/// desejada (a primeira vira a capa). Id faltando, repetido ou de outro
/// local é 400.
/// </summary>
public record ReorderPhotosRequest(List<Guid> PhotoIds);

public record PriceTableResponse(decimal FirstHour, decimal AdditionalHour, decimal? DailyRate, decimal? MonthlyRate);

public record AvailabilityResponse(int TotalSpots, int AvailableSpots, DateTime UpdatedAt);

/// <summary>Local do dono (qualquer tipo), como devolvido na área do dono.</summary>
public record ParkingLotResponse(
    Guid Id,
    Guid OwnerId,
    /// <summary>Tipo do local: "parking", "beachKiosk", "bar", "pizzeria", "cafe", "beautyStudio", "iceCreamShop", "bakery", "perfumery" ou "steakhouse".</summary>
    string Type,
    string Name,
    string Address,
    string? Neighborhood,
    /// <summary>CEP normalizado "00000-000"; null = não informado.</summary>
    string? PostalCode,
    double Latitude,
    double Longitude,
    string? Phone,
    string? WhatsApp,
    string? OpeningHours,
    /// <summary>Foto de capa (primeira da galeria); null sem fotos.</summary>
    string? PhotoUrl,
    /// <summary>Galeria ordenada (até 8; a primeira é a capa); vazio = sem fotos.</summary>
    IReadOnlyList<ParkingLotPhotoResponse> Photos,
    /// <summary>Quantidade de fotos da galeria.</summary>
    int PhotoCount,
    /// <summary>Comodidades pelos códigos da API (covered, wifi, pix...); vazio = nenhuma.</summary>
    IReadOnlyList<string> Amenities,
    /// <summary>Descrição livre do local; null = não informada.</summary>
    string? Description,
    /// <summary>Faixa de preço 1–4 (demais tipos); null = não informada ou estacionamento.</summary>
    int? PriceLevel,
    /// <summary>Movimento ao vivo: "unknown", "quiet", "moderate" ou "busy" (estacionamento: sempre "unknown").</summary>
    string LiveStatus,
    /// <summary>Quando o movimento foi informado (UTC, ISO 8601); null quando "unknown".</summary>
    DateTime? LiveStatusUpdatedAt,
    /// <summary>Etiquetas livres do local; vazio = nenhuma.</summary>
    IReadOnlyList<string> Tags,
    bool IsActive,
    /// <summary>Tabela de preços (estacionamento; demais tipos devolvem zeros — ignore pelo tipo).</summary>
    PriceTableResponse PriceTable,
    /// <summary>Vagas (estacionamento; demais tipos devolvem zeros — ignore pelo tipo).</summary>
    AvailabilityResponse Availability,
    /// <summary>Horário estruturado (segunda a domingo); vazio = não informado.</summary>
    IReadOnlyList<OpeningHourResponse> WeeklyHours,
    /// <summary>Aberto agora (fuso America/Sao_Paulo); null = horário não informado.</summary>
    bool? IsOpenNow,
    /// <summary>Ex.: "Aberto agora · fecha às 22:00", "Fechado · abre amanhã às 08:00".</summary>
    string? OpeningStatusLabel,
    /// <summary>Horário de hoje: "08:00–22:00", "24 horas" ou "Fechado".</summary>
    string? TodayHoursLabel,
    /// <summary>Média das avaliações visíveis (1–5, 1 casa); null sem avaliações.</summary>
    double? AverageRating,
    /// <summary>Quantidade de avaliações visíveis.</summary>
    int ReviewCount,
    /// <summary>
    /// Tem cardápio/serviços com itens (demais tipos; estacionamento é sempre
    /// false). Categoria vazia sem nenhum item não conta: hasMenu é
    /// menuItemCount &gt; 0.
    /// </summary>
    bool HasMenu,
    /// <summary>Quantidade de itens do cardápio (todas as categorias); 0 sem cardápio.</summary>
    int MenuItemCount,
    /// <summary>
    /// Tem câmera pública (ao vivo no detalhe público): hasLiveCamera é
    /// liveCameraCount &gt; 0. Câmera privada não conta.
    /// </summary>
    bool HasLiveCamera,
    /// <summary>Quantidade de câmeras públicas; 0 sem nenhuma pública.</summary>
    int LiveCameraCount,
    /// <summary>
    /// Câmeras do local na visão do dono (públicas e privadas, até 4,
    /// ordenadas por sortOrder); vazio = sem câmera cadastrada. A gestão
    /// completa é em /parking-lots/{id}/cameras.
    /// </summary>
    IReadOnlyList<PlaceCameraResponse> Cameras,
    /// <summary>
    /// Tem cupom pegável agora (campanha ativa, na janela e não esgotada):
    /// hasCoupon é couponCount &gt; 0. A gestão é em
    /// /parking-lots/{id}/coupons.
    /// </summary>
    bool HasCoupon,
    /// <summary>Quantidade de campanhas de cupom pegáveis agora; 0 sem nenhuma.</summary>
    int CouponCount,
    /// <summary>Aprovação: "pending" | "approved" | "rejected" | "suspended".</summary>
    string ApprovalStatus,
    /// <summary>Motivo da recusa/suspensão; null sem recusa/suspensão.</summary>
    string? RejectionReason,
    DateTime? SubmittedAtUtc,
    DateTime? ReviewedAtUtc,
    /// <summary>Aprovado = selo "Local verificado".</summary>
    bool IsVerified,
    /// <summary>
    /// Total de eventos cadastrados na agenda (ativos + pausados) — o
    /// atalho "Eventos (N)" da área do dono. A gestão é em
    /// /parking-lots/{id}/events.
    /// </summary>
    int EventCount,
    /// <summary>
    /// Reservas de mesa/vaga ligadas neste local. A configuração é em
    /// PUT /parking-lots/{id}/reservations/settings e a gestão dos
    /// pedidos em /parking-lots/{id}/reservations.
    /// </summary>
    bool ReservationsEnabled,
    /// <summary>
    /// Capacidade reservável por horário sobreposto (1–200): vagas no
    /// estacionamento, mesas nos demais (horários no estúdio). Padrão 10.
    /// </summary>
    int ReservationCapacity,
    /// <summary>
    /// Pedidos de reserva pendentes aguardando decisão (sem contar os
    /// já expirados pelo horário) — o badge "Reservas (N)" do dono.
    /// </summary>
    int PendingReservationsCount,
    DateTime CreatedAt,
    DateTime UpdatedAt);


/// <summary>
/// Transferência de local para outra conta dona existente
/// (POST /parking-lots/{id}/transfer pelo dono atual e
/// POST /admin-api/places/{id}/transfer pela administração).
/// <paramref name="ConfirmEmail"/> precisa repetir
/// <paramref name="Email"/> exatamente (sem diferenciar
/// maiúsculas): confirmação contra erro de digitação, porque a
/// transferência tira o local da conta de quem transfere na hora.
/// </summary>
public record TransferPlaceRequest(string? Email, string? ConfirmEmail);

/// <summary>Resultado da transferência: dono anterior e novo dono.</summary>
public record TransferPlaceResponse(
    Guid PlaceId,
    string PlaceName,
    string Type,
    string ApprovalStatus,
    Guid PreviousOwnerId,
    string PreviousOwnerName,
    string PreviousOwnerEmail,
    Guid NewOwnerId,
    string NewOwnerName,
    string NewOwnerEmail,
    string Message);
