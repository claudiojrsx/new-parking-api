namespace Parking.Application.Dtos;

/// <summary>
/// Visão pública de um local (busca sem login), de qualquer tipo. Não
/// expõe OwnerId nem dados internos: só o que ajuda a
/// decidir onde ir. Campos por tipo: estacionamento usa
/// <see cref="PriceTable"/>/<see cref="Availability"/> (e devolve
/// priceLevel null, liveStatus "unknown"); os demais tipos usam
/// <see cref="PriceLevel"/>/<see cref="LiveStatus"/> (e devolve tabela e
/// vagas zeradas — o front decide o que mostrar pelo <see cref="Type"/>).
/// </summary>
public record PublicParkingLotResponse(
    Guid Id,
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
    /// <summary>Texto livre legado; o horário que vale é o estruturado abaixo.</summary>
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
    PriceTableResponse PriceTable,
    AvailabilityResponse Availability,
    /// <summary>Horário estruturado (segunda a domingo); vazio = não informado.</summary>
    IReadOnlyList<OpeningHourResponse> WeeklyHours,
    /// <summary>Aberto agora (fuso America/Sao_Paulo); null = horário não informado.</summary>
    bool? IsOpenNow,
    /// <summary>Ex.: "Aberto agora · fecha às 22:00", "Fechado · abre amanhã às 08:00".</summary>
    string? OpeningStatusLabel,
    /// <summary>Horário de hoje: "08:00–22:00", "24 horas" ou "Fechado".</summary>
    string? TodayHoursLabel,
    /// <summary>Distância em km até o ponto de referência; null quando a busca não informou coordenadas.</summary>
    double? DistanceKm,
    /// <summary>Média das avaliações visíveis (1–5, 1 casa); null sem avaliações.</summary>
    double? AverageRating,
    /// <summary>Quantidade de avaliações visíveis.</summary>
    int ReviewCount,
    /// <summary>
    /// Tem cardápio/serviços com itens (demais tipos; estacionamento é sempre
    /// false). É o sinal para mostrar o botão "Ver cardápio":
    /// hasMenu = menuItemCount &gt; 0.
    /// </summary>
    bool HasMenu,
    /// <summary>Quantidade de itens do cardápio (todas as categorias); 0 sem cardápio.</summary>
    int MenuItemCount,
    /// <summary>
    /// Tem câmera pública para assistir ao vivo: hasLiveCamera é
    /// liveCameraCount &gt; 0 — é o sinal para mostrar o botão "Ao vivo".
    /// Câmera privada não conta e nunca aparece aqui.
    /// </summary>
    bool HasLiveCamera,
    /// <summary>Quantidade de câmeras públicas; 0 sem nenhuma pública.</summary>
    int LiveCameraCount,
    /// <summary>
    /// Câmeras públicas do local (até 4, ordenadas por sortOrder),
    /// somente as públicas — a URL de uma câmera privada nunca aparece
    /// em resposta pública. O servidor não faz proxy: o navegador do
    /// visitante conecta direto na streamUrl (HTTPS + CORS na origem).
    /// </summary>
    IReadOnlyList<PublicPlaceCameraResponse> Cameras,
    /// <summary>
    /// Tem cupom pegável agora (campanha ativa, na janela e não esgotada):
    /// hasCoupon é couponCount &gt; 0 — é o sinal para mostrar o selo de
    /// cupom no card. As campanhas são em
    /// GET /public/parking-lots/{id}/coupons.
    /// </summary>
    bool HasCoupon,
    /// <summary>Quantidade de campanhas de cupom pegáveis agora; 0 sem nenhuma.</summary>
    int CouponCount,
    /// <summary>Aprovado pela administração = selo "Local verificado" (público só traz aprovados).</summary>
    bool IsVerified,
    /// <summary>
    /// Tem evento ativo com ocorrência na janela pública de 14 dias
    /// (hoje até hoje + 13, ou o de ontem ainda rolando) — selo de agenda
    /// no card. Evento pausado e único vencido não contam.
    /// </summary>
    bool HasEvents,
    /// <summary>Quantidade de eventos ATIVOS cadastrados (pausado não conta).</summary>
    int EventCount,
    /// <summary>
    /// Primeiro evento de hoje por horário (o de ontem ainda rolando vem
    /// primeiro, com isOngoing); null = nada hoje. Alimenta o selo
    /// "Hoje: ..." e o filtro onlyHappeningToday da busca.
    /// </summary>
    TodayEventResponse? TodayEvent,
    /// <summary>
    /// O local aceita pedido de reserva (mesa/horário nos demais, vaga no
    /// estacionamento) — é o sinal para mostrar o botão "Reservar".
    /// Pedir exige login: POST /public/parking-lots/{id}/reservations.
    /// </summary>
    bool ReservationsEnabled,
    /// <summary>
    /// Capacidade reservável por horário sobreposto (1–200): vagas no
    /// estacionamento, mesas nos demais (horários no estúdio).
    /// </summary>
    int ReservationCapacity);

/// <summary>
/// Cidade com locais públicos aprovados (filtro principal da busca):
/// derivada do endereço cadastrado ("..., Bairro, Cidade - UF"), com
/// contagem e centro (mediana das coordenadas) para o mapa voar até lá.
/// Slug é o valor estável de ?cidade= na URL do front.
/// </summary>
public record PublicCityResponse(
    string Name,
    string State,
    string Slug,
    int PlaceCount,
    double Latitude,
    double Longitude);

/// <summary>
/// Faixa "Ao vivo na cidade" da home (GET /public/parking-lots/live):
/// contagens reais e agregadas dos locais ativos/aprovados do recorte
/// (cidade pelo slug de ?cidade= ou raio de 10 km das coordenadas).
/// OpenNow só conta horário cadastrado aberto agora (America/Sao_Paulo);
/// EventsToday conta locais com evento da agenda hoje; LiveMusicOpen
/// conta abertos com a comodidade música ao vivo cadastrada;
/// CouponPlaces conta locais com cupom pegável agora; BusyNow conta
/// movimento moderado/movimentado informado nas últimas 6 horas.
/// Zero é dado honesto: o front esconde o item zerado.
/// </summary>
public record PublicLiveSummaryResponse(
    DateTime GeneratedAt,
    string? CityName,
    int TotalPlaces,
    int OpenNow,
    int EventsToday,
    int LiveMusicOpen,
    int CouponPlaces,
    int BusyNow);

/// <summary>
/// Um ponto do mapa de calor de movimento
/// (GET /public/parking-lots/heatmap, sem login): só local ativo e
/// aprovado, só coordenada pública do local e intensidade — nenhum
/// dado pessoal, nenhum dado do dono.
/// <paramref name="Intensity"/> é o peso normalizado 0–1 para a
/// camada de calor: nos demais tipos vem do movimento informado pelo
/// dono (quiet = 0,35, moderate = 0,65, busy = 1,0); no
/// estacionamento é a ocupação das vagas (1 − livres/total, só quando
/// o total é conhecido e maior que zero; estacionamento vazio,
/// ocupação 0, fica fora — sem movimento, sem calor).
/// <paramref name="Source"/> diz de onde veio a intensidade:
/// "liveStatus" (movimento informado) ou "parkingOccupancy"
/// (ocupação de vagas). <paramref name="LiveStatus"/> é
/// "quiet"/"moderate"/"busy" quando Source é liveStatus e null no
/// estacionamento (ocupação não vira rótulo inventado).
/// <paramref name="Type"/> é o código do tipo do local, igual ao da
/// busca pública. <paramref name="UpdatedAt"/> é quando o movimento/
/// as vagas foram informados pela última vez (UTC, ISO 8601) — o
/// endpoint só devolve ponto informado dentro da janela pedida
/// (maxAgeHours, padrão 24 h), então ponto velho não pinta o mapa
/// como se fosse agora.
/// </summary>
public record PublicHeatmapPointResponse(
    Guid Id,
    string Type,
    double Latitude,
    double Longitude,
    double Intensity,
    string Source,
    string? LiveStatus,
    DateTime UpdatedAt);

/// <summary>
/// Mapa de calor de movimento (GET /public/parking-lots/heatmap, sem
/// login): retrato leve dos pontos de movimento ao vivo existentes,
/// para a camada de calor do mapa. <paramref name="GeneratedAt"/> é
/// quando o retrato foi montado (UTC, ISO 8601; a resposta é cacheada
/// ~1 min no servidor e no navegador).
/// <paramref name="MaxAgeHours"/> é a janela de frescor aplicada (só
/// entra movimento/vagas informados nas últimas N horas; padrão 24,
/// aceito de 1 a 168). <paramref name="TotalPoints"/> é quantos
/// pontos casaram antes do teto de resposta (2.000, os de maior
/// intensidade primeiro) — TotalPoints maior que Points.Count =
/// resposta truncada pelo teto. Lista vazia é resposta normal (sem
/// movimento recente informado), não erro: o front esconde a camada
/// ou avisa que ainda não há movimento informado.
/// </summary>
public record PublicHeatmapResponse(
    DateTime GeneratedAt,
    int MaxAgeHours,
    int TotalPoints,
    IReadOnlyList<PublicHeatmapPointResponse> Points);
