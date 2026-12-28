namespace Parking.Application.Dtos;

/// <summary>
/// Criar/editar campanha de cupom (POST/PUT do dono). Título de 3 a 80
/// caracteres; descrição/regras opcional até 300. <paramref name="EndsAt"/>
/// é obrigatório (ISO 8601 UTC) e, com a campanha ativa, precisa ser futuro;
/// <paramref name="StartsAt"/> opcional (null/omitido = vale desde já) e
/// deve ser antes do fim. <paramref name="UsageLimit"/> é o limite total de
/// cupons <b>pegos</b> (claims) — null/omitido = sem limite; informado, de 1
/// a 100000. <paramref name="IsActive"/> omitido assume true na criação e
/// preserva o estado na edição (pausar/reativar também tem o PATCH
/// .../active). Máximo de 20 campanhas por local.
/// <paramref name="PointsCost"/> é o custo em pontos de fidelidade:
/// null/omitido/0 = campanha normal (pegável sem login); de 10 a 10000 =
/// recompensa, que só quem está logado e tem saldo pega, debitando os
/// pontos ao pegar. Fora disso é 400 em português.
/// </summary>
public record UpsertCouponCampaignRequest(
    string? Title,
    string? Description,
    DateTime? StartsAt,
    DateTime? EndsAt,
    int? UsageLimit,
    bool? IsActive,
    int? PointsCost = null);

/// <summary>Pausar/reativar campanha (PATCH .../active): isActive é obrigatório.</summary>
public record SetCouponCampaignActiveRequest(bool? IsActive);

/// <summary>
/// Campanha na área do dono, com contadores. <paramref name="RemainingCount"/>
/// é quantos cupons ainda podem ser pegos (usageLimit − claimedCount, nunca
/// negativo); null = sem limite. <paramref name="Status"/> calculado no
/// servidor: "active" (pegável agora), "paused" (isActive false),
/// "scheduled" (startsAt no futuro), "expired" (endsAt já passou) ou
/// "exhausted" (limite de pegos atingido). Precedência quando mais de um se
/// aplica: expired &gt; paused &gt; scheduled &gt; exhausted &gt; active.
/// Datas em UTC (ISO 8601). <paramref name="PointsCost"/> null = campanha
/// normal; preenchido = recompensa de pontos (ver Upsert).
/// <paramref name="PointsIssued"/> é o total de pontos já emitidos para
/// visitantes que usaram cupons desta campanha (+10 por cupom vinculado
/// validado), para o dono enxergar o custo de fidelidade da campanha.
/// </summary>
public record CouponCampaignResponse(
    Guid Id,
    Guid ParkingLotId,
    string Title,
    string? Description,
    DateTime? StartsAt,
    DateTime EndsAt,
    int? UsageLimit,
    bool IsActive,
    int ClaimedCount,
    int RedeemedCount,
    int? RemainingCount,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int? PointsCost = null,
    int PointsIssued = 0);

/// <summary>
/// Campanha pública do local (GET /public/parking-lots/{id}/coupons): só as
/// ativas dentro da janela — pausadas, futuras e expiradas não aparecem;
/// esgotada aparece marcada <paramref name="Status"/> "exhausted" (para a
/// tela mostrar o estado em vez de sumir), as demais "active".
/// <paramref name="RemainingCount"/> null = sem limite.
/// <paramref name="PointsCost"/> null = campanha normal; preenchido =
/// recompensa de pontos (pegar exige login e saldo — sem login é 401 e
/// sem saldo é 400 dizendo quantos faltam).
/// </summary>
public record PublicCouponCampaignResponse(
    Guid Id,
    Guid ParkingLotId,
    string Title,
    string? Description,
    DateTime? StartsAt,
    DateTime EndsAt,
    int? RemainingCount,
    string Status,
    int? PointsCost = null);

/// <summary>
/// Cupom pego pelo visitante (resposta do claim e item do status em lote —
/// "meus cupons"). <paramref name="Code"/> é o código legível
/// MARE-XXXX-XXXX para mostrar no balcão. <paramref name="Status"/>:
/// "claimed" (pego, ainda não usado), "redeemed" (já usado) ou "expired"
/// (janela acabou sem uso); no status em lote também pode vir "paused"
/// (campanha pausada — ou reagendada para o futuro — depois de pego; volta a
/// valer se o dono reativar dentro da janela). No claim,
/// <paramref name="AlreadyClaimed"/> true = este aparelho já tinha pego e o
/// código devolvido é o mesmo de antes (mesmo se já usado/expirado, com o
/// status correspondente); no status em lote vem sempre false.
/// </summary>
public record CouponClaimResponse(
    string Code,
    Guid CampaignId,
    Guid ParkingLotId,
    string PlaceName,
    string Title,
    string? Description,
    DateTime EndsAt,
    string Status,
    DateTime ClaimedAt,
    DateTime? RedeemedAt,
    bool AlreadyClaimed);

/// <summary>
/// Status de vários códigos de uma vez (POST /public/coupons/status, para a
/// tela "meus cupons" com os códigos guardados no aparelho): máximo de 100
/// códigos; repetidos contam uma vez, desconhecidos são omitidos da
/// resposta (o front limpa os mortos comparando o que pediu com o que
/// voltou) e a ordem pedida é preservada. A normalização aceita
/// maiúsculas/minúsculas, espaços e hífens opcionais.
/// </summary>
public record CouponStatusRequest(IReadOnlyList<string>? Codes);

/// <summary>
/// Validar/resgatar um código no balcão (POST
/// /parking-lots/{id}/coupons/validate, dono autenticado). O código aceita
/// maiúsculas/minúsculas, espaços e hífens opcionais ("mare xxxx xxxx",
/// "MAREXXXXXXXX" e até só os 8 caracteres depois do MARE).
/// </summary>
public record ValidateCouponRequest(string? Code);

/// <summary>
/// Resultado da validação no balcão: HTTP 200 para todos os desfechos de
/// negócio (a tela mostra pelo <paramref name="Status"/>), exceto local de
/// outro dono (404), sem login (401) e código vazio (400).
/// <paramref name="Status"/>: "redeemed" (resgatado agora — uso único),
/// "alreadyUsed" (já tinha sido resgatado), "expired" (validade acabou),
/// "exhausted" (limite da campanha atingido — só quando o dono reduziu o
/// limite depois dos resgates), "notFound" (código não existe),
/// "wrongPlace" (cupom de outro local), "notStarted" (campanha ainda não
/// começou) ou "paused" (campanha pausada). <paramref name="Message"/> é o
/// texto pronto em português para a tela. <paramref name="Code"/> é o
/// código normalizado; <paramref name="ParkingLotId"/>/
/// <paramref name="PlaceName"/> são o local onde se tentou validar;
/// <paramref name="CampaignId"/>/<paramref name="Title"/> só vêm quando o
/// cupom é deste local (null em notFound/wrongPlace, para não vazar a
/// campanha de outro dono). <paramref name="RedeemedAt"/> vem em redeemed e
/// alreadyUsed.
/// </summary>
public record ValidateCouponResponse(
    string Status,
    string Message,
    string Code,
    Guid? CampaignId,
    Guid ParkingLotId,
    string PlaceName,
    string? Title,
    DateTime? ClaimedAt,
    DateTime? RedeemedAt);

/// <summary>
/// Contadores de uma campanha (pegos/resgatados e pontos de fidelidade
/// já emitidos por cupons dela validados), para os DTOs do dono.
/// </summary>
public record CouponCampaignCounts(int ClaimedCount, int RedeemedCount,
    int PointsIssued = 0);
