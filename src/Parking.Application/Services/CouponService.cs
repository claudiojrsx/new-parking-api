using System.Security.Cryptography;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Cupons dos locais (estacionamento, quiosque ou bar — qualquer tipo): o
/// dono cria campanhas (vantagem + janela + limite opcional), o visitante
/// pega um código sem login e o dono valida/resgata o código no balcão.
///
/// Decisões do desenho:
/// - O limite da campanha é de cupons <b>pegos</b> (claims), não de
///   resgates: é o teto que o dono controla ("restam X") e quem pegou
///   dentro do limite resgata até o fim da janela. A validação só responde
///   "exhausted" se o dono reduzir o limite depois, abaixo dos resgates já
///   feitos.
/// - Um cupom por aparelho por campanha, mesmo padrão das avaliações: o
///   front guarda um token aleatório no aparelho, envia no header
///   <c>X-Device-Token</c> e o servidor grava só o hash SHA-256 dele.
///   Pegar de novo devolve o mesmo código (mesmo já usado/expirado, com o
///   status correspondente), sem contar de novo no limite nem na métrica.
/// - Código curto e legível (<c>MARE-XXXX-XXXX</c>, alfabeto sem ambíguos),
///   gerado com RNG criptográfico e único no banco; a validação normaliza
///   maiúsculas/espaços/hífens opcionais.
/// - Concorrência: pegar e validar rodam em transação com lock da linha da
///   campanha — o limite não estoura em corrida e o mesmo código não
///   resgata duas vezes. Colisão de código gerado desfaz e tenta de novo.
/// - Conta opcional: pegar logado vincula o cupom à conta (um por conta
///   por campanha, de qualquer aparelho) e o merge no login vincula os
///   cupons anônimos do aparelho sem roubar de outra conta. Anônimo
///   continua igual a sempre.
/// - Métricas: claim novo registra <c>couponClaim</c> e resgate de verdade
///   registra <c>couponRedeem</c>, pelo servidor, na mesma transação. O
///   endpoint público de eventos recusa esses tipos (não estão no mapa do
///   MetricsService), para ninguém inflar o painel na mão.
/// - Pontos e fidelidade: cupom vinculado a uma conta validado rende +10
///   pontos (uma vez por claim, dedupe no banco; anônimo não gera) e
///   campanha com pointsCost é recompensa — só logado com saldo pega,
///   debitando na mesma transação do claim (ver PointsService). Sem
///   reembolso automático se a recompensa expirar sem uso (v1).
/// </summary>
public class CouponService(
    IParkingLotRepository parkingLots,
    ICouponRepository coupons,
    IParkingLotEventRepository events,
    IUserRepository users,
    NotificationService notificationService,
    PointsService pointsService,
    IRealtimeNotifier realtime,
    PlanGate planGate,
    TimeProvider timeProvider)
{
    /// <summary>Máximo de campanhas por local (todas, ativas ou não).</summary>
    public const int MaxCampaignsPerLot = 20;

    /// <summary>Máximo de códigos por chamada do status em lote.</summary>
    public const int MaxStatusCodes = 100;

    // Alfabeto do código sem caracteres ambíguos (sem I, L, O, 0, 1):
    // 31 símbolos, 8 posições ≈ 40 bits — legível no balcão e inviável de
    // adivinhar em massa (com o limite de 30/min por IP no claim/status).
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int MaxClaimAttempts = 5;

    /// <summary>Colisão de índice único dentro da transação: desfaz e tenta de novo.</summary>
    private sealed class RetryClaimException : Exception;

    // ----- dono (autenticado) -----

    /// <summary>Campanhas do local do dono com contadores. Outro dono: 404.</summary>
    public async Task<IReadOnlyList<CouponCampaignResponse>> ListMineAsync(
        Guid ownerId, Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var campaigns = await coupons.ListCampaignsByLotAsync(lot.Id, cancellationToken);
        var counts = await coupons.CountsByCampaignsAsync(
            campaigns.Select(c => c.Id).ToList(), cancellationToken);
        var now = NowUtc();
        return campaigns
            .Select(c => ToResponse(c, counts.GetValueOrDefault(c.Id), now))
            .ToList();
    }

    /// <summary>
    /// Cria campanha (teto de <see cref="MaxCampaignsPerLot"/> por local).
    /// isActive omitido assume true; campanha ativa exige endsAt futuro.
    /// </summary>
    public async Task<CouponCampaignResponse> CreateAsync(Guid ownerId, Guid parkingLotId,
        UpsertCouponCampaignRequest request, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var fields = ParseFields(request, isActiveDefault: true);
        // Trava de plano: criar campanha é Plus ou acima; campanha
        // com pointsCost (recompensa de pontos) é Pro/Multi. Pegar e
        // validar cupom já existente NÃO trava (grandfather).
        await RequirePlanForCampaignAsync(ownerId, fields.PointsCost,
            cancellationToken);
        ValidateWindow(fields, NowUtc());

        var existing = await coupons.ListCampaignsByLotAsync(lot.Id, cancellationToken);
        if (existing.Count >= MaxCampaignsPerLot)
            throw new ValidationException(
                $"Cada local comporta no máximo {MaxCampaignsPerLot} campanhas de cupom. " +
                "Exclua uma campanha para cadastrar outra.");

        var campaign = CouponCampaign.Create(lot.Id, fields.Title, fields.Description,
            fields.StartsAt, fields.EndsAt, fields.UsageLimit, fields.IsActive, NowUtc(),
            fields.PointsCost);
        // Via DbSet, não só pela navegação (lição dos horários/câmeras).
        coupons.AddCampaign(campaign);
        await coupons.SaveChangesAsync(cancellationToken);
        // Central de alertas: campanha que nasce ativa em local aprovado
        // avisa quem favoritou (dedupe por campanha no NotificationService).
        if (campaign.IsActive)
            await notificationService.NotifyCouponCampaignActivatedAsync(
                lot, campaign, cancellationToken);
        return ToResponse(campaign, counts: null, NowUtc());
    }

    /// <summary>
    /// Edita a campanha (substitui os campos; isActive omitido preserva o
    /// estado). Reduzir o limite abaixo dos cupons já pegos é permitido: a
    /// campanha fica "exhausted" e ninguém pega mais; reduzir abaixo dos já
    /// resgatados faz a validação responder "exhausted" para os restantes.
    /// Campanha de outro local/dono: 404.
    /// </summary>
    public async Task<CouponCampaignResponse> UpdateAsync(Guid ownerId, Guid parkingLotId,
        Guid campaignId, UpsertCouponCampaignRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var campaign = await GetCampaignOfLotAsync(lot.Id, campaignId, cancellationToken);
        var fields = ParseFields(request, isActiveDefault: campaign.IsActive);
        // Trava de plano também na edição (mesma regra da criação,
        // pelo pointsCost resultante: tirar o custo de uma recompensa
        // antiga só exige Plus; manter/pôr custo exige Pro/Multi).
        await RequirePlanForCampaignAsync(ownerId, fields.PointsCost,
            cancellationToken);
        ValidateWindow(fields, NowUtc());
        var wasActive = campaign.IsActive;

        campaign.Update(fields.Title, fields.Description, fields.StartsAt, fields.EndsAt,
            fields.UsageLimit, fields.IsActive, NowUtc(), fields.PointsCost);
        await coupons.SaveChangesAsync(cancellationToken);
        // Editar ativando uma campanha pausada também é "cupom novo" para
        // quem favoritou (o dedupe impede repetir em reativações futuras).
        if (!wasActive && campaign.IsActive)
            await notificationService.NotifyCouponCampaignActivatedAsync(
                lot, campaign, cancellationToken);

        var counts = await coupons.CountsByCampaignsAsync([campaign.Id], cancellationToken);
        return ToResponse(campaign, counts.GetValueOrDefault(campaign.Id), NowUtc());
    }

    /// <summary>Pausa/reativa a campanha sem mexer no resto.</summary>
    public async Task<CouponCampaignResponse> SetActiveAsync(Guid ownerId, Guid parkingLotId,
        Guid campaignId, SetCouponCampaignActiveRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.IsActive is null)
            throw new ValidationException("Informe isActive (true para reativar, false para pausar).");

        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var campaign = await GetCampaignOfLotAsync(lot.Id, campaignId, cancellationToken);
        // Trava de plano só ao ATIVAR (recompensa antiga = Pro/Multi;
        // campanha comum = Plus ou acima). Pausar é sempre permitido:
        // dono sem plano pago pode parar a campanha quando quiser.
        if (request.IsActive.Value)
            await RequirePlanForCampaignAsync(ownerId, campaign.PointsCost,
                cancellationToken);
        // Reativar campanha já vencida não faz sentido: a tela mostraria
        // "expired" do mesmo jeito, então barra com explicação (edite o
        // endsAt para estender). Pausar é sempre permitido.
        if (request.IsActive.Value && campaign.EndsAtUtc <= NowUtc())
            throw new ValidationException(
                "Esta campanha já venceu (endsAt no passado). Edite a validade para reativá-la.");

        var wasActive = campaign.IsActive;
        campaign.SetActive(request.IsActive.Value, NowUtc());
        await coupons.SaveChangesAsync(cancellationToken);
        // Reativar avisa quem favoritou e ainda não tinha o aviso desta
        // campanha (dedupe); quem já foi avisado não recebe de novo.
        if (!wasActive && campaign.IsActive)
            await notificationService.NotifyCouponCampaignActivatedAsync(
                lot, campaign, cancellationToken);

        var counts = await coupons.CountsByCampaignsAsync([campaign.Id], cancellationToken);
        return ToResponse(campaign, counts.GetValueOrDefault(campaign.Id), NowUtc());
    }

    /// <summary>Exclui a campanha; os cupons pegos dela caem em cascata.</summary>
    public async Task DeleteAsync(Guid ownerId, Guid parkingLotId, Guid campaignId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var campaign = await GetCampaignOfLotAsync(lot.Id, campaignId, cancellationToken);
        coupons.RemoveCampaign(campaign);
        await coupons.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Valida/resgata um código no balcão do local do dono. Todos os
    /// desfechos de negócio voltam 200 com status + mensagem em português
    /// (redeemed, alreadyUsed, expired, exhausted, notFound, wrongPlace,
    /// notStarted, paused) — ver <see cref="ValidateCouponResponse"/>. Só
    /// código vazio é 400 e local de outro dono é 404. O resgate é uso
    /// único e atômico: transação + lock da campanha, então duas validações
    /// simultâneas do mesmo código resgatam uma vez só (a outra recebe
    /// alreadyUsed) e o evento couponRedeem nasce junto. Cupom vinculado
    /// a uma conta rende +10 pontos de fidelidade na mesma transação
    /// (uma vez por claim; anônimo não gera; alreadyUsed não duplica) e
    /// o aviso pointsEarned sai depois do commit.
    /// </summary>
    public async Task<ValidateCouponResponse> ValidateAsync(Guid ownerId, Guid parkingLotId,
        ValidateCouponRequest request, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var code = NormalizeCode(request.Code);
        if (code.Length == 0)
            throw new ValidationException("Informe o código do cupom.");

        // Primeira leitura (somente leitura) para achar a campanha e travar
        // a linha certa; a decisão de verdade é relida dentro da transação.
        var peek = await coupons.GetClaimByCodeAsync(code, tracked: false, cancellationToken);
        if (peek is null)
            return Validation("notFound", "Cupom não encontrado. Confira o código e tente de novo.",
                code, lot, campaign: null, claim: null);
        if (peek.ParkingLotId != lot.Id)
            return Validation("wrongPlace", "Este cupom é de outro local.",
                code, lot, campaign: null, claim: null);

        var (response, earned) = await coupons.InTransactionAsync(async () =>
        {
            await coupons.LockCampaignAsync(peek.CampaignId, cancellationToken);
            // Relê rastreado depois do lock: outra validação simultânea já
            // pode ter resgatado (e o lock fez esta esperar).
            var claim = await coupons.GetClaimByCodeAsync(code, tracked: true, cancellationToken);
            if (claim is null || claim.ParkingLotId != lot.Id || claim.Campaign is null)
                return (Validation("notFound",
                    "Cupom não encontrado. Confira o código e tente de novo.",
                    code, lot, campaign: null, claim: null), (PointsEarnedInfo?)null);

            var campaign = claim.Campaign;
            var now = NowUtc();
            if (claim.RedeemedAtUtc is not null)
                return (Validation("alreadyUsed", "Este cupom já foi usado.",
                    code, lot, campaign, claim), (PointsEarnedInfo?)null);
            if (campaign.EndsAtUtc <= now)
                return (Validation("expired", "Este cupom já venceu.",
                    code, lot, campaign, claim), (PointsEarnedInfo?)null);
            if (campaign.StartsAtUtc is { } starts && starts > now)
                return (Validation("notStarted", "Esta campanha ainda não começou.",
                    code, lot, campaign, claim), (PointsEarnedInfo?)null);
            // Local suspenso (ou fora do ar) não valida cupom já pego:
            // o código não é queimado e volta a valer se o local reativar
            // dentro da validade da campanha.
            if (lot.ApprovalStatus != PlaceApprovalStatus.Approved)
                return (Validation("paused",
                    "Este local está suspenso no momento e o cupom não pode ser usado agora. " +
                    "Ele não foi queimado: se o local voltar ao ar dentro da validade, o código continua valendo.",
                    code, lot, campaign, claim), (PointsEarnedInfo?)null);
            if (!campaign.IsActive)
                return (Validation("paused", "Esta campanha está pausada no momento.",
                    code, lot, campaign, claim), (PointsEarnedInfo?)null);
            // Limite é de pegos; exhausted aqui só se o dono reduziu o
            // limite depois, abaixo dos resgates já feitos.
            if (campaign.UsageLimit is { } limit
                && await coupons.CountRedeemedAsync(campaign.Id, cancellationToken) >= limit)
                return (Validation("exhausted", "Os cupons desta campanha já se esgotaram.",
                    code, lot, campaign, claim), (PointsEarnedInfo?)null);

            claim.Redeem(now);
            await events.AddRangeAsync(
                [ParkingLotEvent.Create(lot.Id, ParkingLotEventType.CouponRedeem, now)],
                cancellationToken);
            // Fidelidade: cupom vinculado rende +10 na mesma transação
            // (lock do usuário depois do lock da campanha; dedupe por
            // claim no banco). Anônimo devolve null e não gera ponto.
            var earnedInfo = await pointsService.EarnForRedeemedClaimAsync(
                claim, campaign, lot, now, cancellationToken);
            await coupons.SaveChangesAsync(cancellationToken);
            return (Validation("redeemed", "Cupom resgatado com sucesso!",
                code, lot, campaign, claim), earnedInfo);
        }, cancellationToken);

        // Aviso de pontos depois do commit: falha de aviso nunca desfaz
        // o resgate (mesmo padrão dos outros avisos da central). O
        // pointsChanged (tempo real) vai junto, só para a conta dona do
        // saldo — inclusive se ela for o próprio dono do local (o aviso
        // da central é que não nasce nesse caso).
        if (earned is not null)
        {
            await notificationService.NotifyPointsEarnedAsync(
                earned, cancellationToken);
            await realtime.NotifyPointsChangedAsync(
                earned.UserId, new PointsChangedPayload(earned.NewBalance),
                cancellationToken);
        }
        return response;
    }

    // ----- público (sem login) -----

    /// <summary>
    /// Campanhas pegáveis do local ativo: ativas e dentro da janela
    /// (esgotada aparece marcada "exhausted"; pausada, futura e expirada
    /// ficam fora). Local inexistente/inativo: 404.
    /// </summary>
    public async Task<IReadOnlyList<PublicCouponCampaignResponse>> ListPublicAsync(
        Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        var lot = await GetActiveLotAsync(parkingLotId, cancellationToken);
        var now = NowUtc();
        var campaigns = await coupons.ListPublicCampaignsAsync(lot.Id, now, cancellationToken);
        var counts = await coupons.CountsByCampaignsAsync(
            campaigns.Select(c => c.Id).ToList(), cancellationToken);
        return campaigns.Select(campaign =>
        {
            var claimed = counts.GetValueOrDefault(campaign.Id)?.ClaimedCount ?? 0;
            var remaining = Remaining(campaign, claimed);
            return new PublicCouponCampaignResponse(
                campaign.Id, campaign.ParkingLotId, campaign.Title, campaign.Description,
                AsUtc(campaign.StartsAtUtc), AsUtc(campaign.EndsAtUtc)!.Value, remaining,
                remaining == 0 ? "exhausted" : "active", campaign.PointsCost);
        }).ToList();
    }

    /// <summary>
    /// Pega um cupom da campanha (header X-Device-Token; só o hash SHA-256
    /// do token é gravado). Mesmo aparelho de novo devolve o mesmo código
    /// com alreadyClaimed=true — inclusive já usado ou expirado, com o
    /// status correspondente — sem contar no limite nem na métrica. Cupom
    /// novo só com campanha ativa, dentro da janela e abaixo do limite de
    /// pegos; fora disso é 409 em português (pausada/ainda não
    /// começou/vencida/esgotada). Local inativo, campanha inexistente ou de
    /// outro local: 404. A corrida pelo último cupom é serializada pelo
    /// lock da campanha dentro da transação.
    ///
    /// Com login (JWT opcional no endpoint público), o cupom nasce
    /// vinculado à conta e vale <b>um por conta por campanha</b>: pegar de
    /// outro aparelho devolve o mesmo código da conta; se este aparelho já
    /// tinha pego anonimamente, o cupom existente é vinculado à conta e
    /// devolvido (não nasce um segundo). Se o cupom deste aparelho já é de
    /// <b>outra</b> conta, é 409 — vínculo nunca é roubado e a conta não
    /// ganha um segundo código pelo mesmo aparelho. Logado, o header do
    /// aparelho é dispensável (a conta identifica; sem token, a coluna do
    /// hash guarda um valor aleatório que ninguém conhece). Token JWT de
    /// conta já excluída é tratado como anônimo, sem quebrar o fluxo
    /// público. Sem login, tudo igual a sempre — inclusive pegar de novo
    /// no aparelho um cupom que já foi vinculado a uma conta devolve o
    /// mesmo código (quem tem o aparelho tem o código, como hoje).
    ///
    /// Recompensa de pontos (campanha com pointsCost): anônimo é 401
    /// orientando entrar na conta; logado sem saldo é 400 dizendo
    /// quantos pontos tem, quanto custa e quantos faltam; logado com
    /// saldo debita o custo na mesma transação do claim (lock da
    /// campanha, depois lock do usuário — trocas simultâneas da mesma
    /// conta serializam e o saldo nunca fica negativo). Já tendo o
    /// cupom da recompensa na conta, devolve o mesmo código sem debitar
    /// de novo. Campanha normal (sem custo) não muda em nada.
    /// </summary>
    public async Task<CouponClaimResponse> ClaimAsync(Guid parkingLotId, Guid campaignId,
        string? deviceToken, Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        // Conta do JWT precisa existir para vincular; token de conta
        // excluída vira anônimo em vez de erro de FK/500 no endpoint público.
        var accountId = userId is { } id
            && await users.GetByIdAsync(id, cancellationToken) is not null
            ? id
            : (Guid?)null;
        // O hash do aparelho só é exigido depois de saber se a campanha
        // é recompensa: anônimo em recompensa é 401 (entrar na conta),
        // não 400 de token. Logado, o header é dispensável (hash
        // aleatório que ninguém conhece, como sempre).
        var tokenHash = DeviceTokenHash.TryHash(deviceToken)
            ?? (accountId is not null ? DeviceTokenHash.Random() : null);
        var lot = await GetActiveLotAsync(parkingLotId, cancellationToken);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var (claimResponse, spentBalance) = await coupons.InTransactionAsync(async () =>
                {
                    // Lock primeiro: serializa os claims da campanha (limite
                    // e um-por-aparelho/conta valem sob concorrência).
                    if (!await coupons.LockCampaignAsync(campaignId, cancellationToken))
                        throw new NotFoundException("Campanha não encontrada.");
                    var campaign = await coupons.GetCampaignByIdAsync(
                        campaignId, cancellationToken);
                    if (campaign is null || campaign.ParkingLotId != lot.Id)
                        throw new NotFoundException("Campanha não encontrada.");

                    // Recompensa de pontos exige conta: anônimo (ou
                    // token de conta excluída) é 401 orientando entrar,
                    // antes de qualquer outra regra do claim.
                    if (campaign.IsReward && accountId is null)
                        throw new InvalidCredentialsException(
                            "Entre na sua conta para trocar pontos por esta recompensa.");
                    var effectiveTokenHash = tokenHash ?? HashDeviceToken(deviceToken);

                    var now = NowUtc();
                    // Um por conta: já tem cupom desta campanha na conta,
                    // devolve ele (de qualquer aparelho), sem duplicar.
                    if (accountId is { } ownerId)
                    {
                        var byAccount = await coupons.GetClaimByCampaignAndUserAsync(
                            campaign.Id, ownerId, cancellationToken);
                        if (byAccount is not null)
                            return (ToClaimResponse(byAccount, campaign, lot,
                                alreadyClaimed: true, now, forStatusList: false),
                                (int?)null);
                    }

                    var existing = await coupons.GetClaimByCampaignAndTokenHashAsync(
                        campaign.Id, effectiveTokenHash, cancellationToken);
                    if (existing is not null)
                    {
                        if (accountId is { } linkerId)
                        {
                            if (existing.UserId is { } existingOwner
                                && existingOwner != linkerId)
                                throw new ConflictException(
                                    "Este aparelho já pegou um cupom desta campanha " +
                                    "com outra conta. Entre com aquela conta para ver o cupom.");
                            if (existing.UserId is null)
                            {
                                // Já tinha pelo aparelho e agora logou:
                                // vincula o mesmo cupom, sem código novo.
                                existing.LinkToUser(linkerId);
                                await coupons.SaveChangesAsync(cancellationToken);
                            }
                        }
                        return (ToClaimResponse(existing, campaign, lot,
                            alreadyClaimed: true, now, forStatusList: false),
                            (int?)null);
                    }

                    if (!campaign.IsActive)
                        throw new ConflictException("Esta campanha está pausada no momento.");
                    if (campaign.StartsAtUtc is { } starts && starts > now)
                        throw new ConflictException("Esta campanha ainda não começou.");
                    if (campaign.EndsAtUtc <= now)
                        throw new ConflictException("Esta campanha já venceu.");
                    if (campaign.UsageLimit is { } limit
                        && await coupons.CountClaimsAsync(campaign.Id, cancellationToken) >= limit)
                        throw new ConflictException("Os cupons desta campanha já se esgotaram.");

                    var claim = CouponClaim.Create(campaign.Id, lot.Id, GenerateCode(),
                        effectiveTokenHash, now, accountId);
                    coupons.AddClaim(claim);
                    await events.AddRangeAsync(
                        [ParkingLotEvent.Create(lot.Id, ParkingLotEventType.CouponClaim, now)],
                        cancellationToken);
                    // Recompensa: debita os pontos na mesma transação
                    // (lock do usuário depois do lock da campanha). Sem
                    // saldo, lança 400 com os números e a transação
                    // inteira desfaz — nem débito, nem cupom pego. O
                    // saldo novo volta para o pointsChanged pós-commit.
                    int? newBalance = null;
                    if (campaign.IsReward)
                        newBalance = await pointsService.SpendForRewardClaimAsync(
                            accountId!.Value, claim, campaign, lot, now,
                            cancellationToken);
                    // Colisão de código (raríssima) ou corrida de aparelho:
                    // desfaz a transação inteira e tenta de novo com código
                    // novo — no Postgres a transação aborta no erro, então
                    // retry dentro dela não funcionaria.
                    if (!await coupons.TrySaveChangesAsync(cancellationToken))
                        throw new RetryClaimException();

                    return (ToClaimResponse(claim, campaign, lot,
                        alreadyClaimed: false, now, forStatusList: false),
                        newBalance);
                }, cancellationToken);
                // Tempo real depois do commit: gastou pontos na troca,
                // a conta dona do saldo recebe o saldo novo. Claim sem
                // débito (campanha normal ou já tinha o cupom) não emite.
                if (spentBalance is { } balance && accountId is { } spenderId)
                    await realtime.NotifyPointsChangedAsync(
                        spenderId, new PointsChangedPayload(balance),
                        cancellationToken);
                return claimResponse;
            }
            catch (RetryClaimException) when (attempt < MaxClaimAttempts)
            {
                // Tenta de novo: na próxima volta, se a colisão foi do
                // aparelho/conta, o claim existente é devolvido como alreadyClaimed.
            }
        }
    }

    // ----- conta do visitante (autenticado, /me) -----

    /// <summary>
    /// Cupons vinculados à conta (GET /me/coupons), pegos mais
    /// recentemente primeiro, no mesmo formato/status do status em lote
    /// (claimed/redeemed/expired/paused). Cupom anônimo só do aparelho não
    /// aparece até ser vinculado (claim logado ou merge).
    /// </summary>
    public async Task<IReadOnlyList<CouponClaimResponse>> ListMineAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        var claims = await coupons.ListClaimsByUserAsync(userId, cancellationToken);
        var now = NowUtc();
        return claims
            .Select(claim => ToClaimResponse(claim, claim.Campaign!, claim.ParkingLot!,
                alreadyClaimed: false, now, forStatusList: true))
            .ToList();
    }

    /// <summary>
    /// Funde os cupons do aparelho na conta (POST /me/coupons/merge), pelo
    /// token do aparelho: vincula os que estão sem dono e ignora os que já
    /// são da própria conta ou de outra conta (nunca rouba). Conflito —
    /// a conta já tem cupom da campanha e o aparelho tem outro anônimo:
    /// vale um só benefício, o da conta; o duplicado anônimo ainda
    /// utilizável (não resgatado e campanha não vencida) é
    /// <b>invalidado/apagado</b> para não virar um segundo código válido
    /// no balcão (e libera a vaga no limite de pegos). Duplicado já
    /// resgatado ou de campanha vencida fica como está, anônimo, para não
    /// apagar histórico. Devolve a lista final da conta, como o
    /// GET /me/coupons. As campanhas envolvidas são travadas em ordem
    /// fixa dentro da transação, serializando com claim/validação.
    /// </summary>
    public async Task<IReadOnlyList<CouponClaimResponse>> MergeDeviceAsync(
        Guid userId, MergeDeviceRequest request,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = DeviceTokenHash.Hash(request.DeviceToken,
            "Token do aparelho inválido: envie o deviceToken gerado pelo aplicativo.");

        await coupons.InTransactionAsync(async () =>
        {
            var deviceClaims = await coupons.ListClaimsByDeviceTokenHashAsync(
                tokenHash, cancellationToken);
            // Lock das campanhas em ordem determinística (evita deadlock
            // com claim/validação simultâneos das mesmas campanhas).
            foreach (var campaignId in deviceClaims.Select(c => c.CampaignId)
                         .Distinct().OrderBy(id => id))
                await coupons.LockCampaignAsync(campaignId, cancellationToken);

            var now = NowUtc();
            foreach (var claim in deviceClaims)
            {
                if (claim.UserId is not null)
                    continue; // já é da conta ou de outra: nunca rouba
                var accountClaim = await coupons.GetClaimByCampaignAndUserAsync(
                    claim.CampaignId, userId, cancellationToken);
                if (accountClaim is null)
                {
                    claim.LinkToUser(userId);
                }
                else if (claim.RedeemedAtUtc is null
                         && claim.Campaign is not null
                         && claim.Campaign.EndsAtUtc > now)
                {
                    // Duplicado utilizável: invalida para a conta não
                    // ficar com dois códigos válidos da mesma campanha.
                    coupons.RemoveClaim(claim);
                }
                // Resgatado/vencido em conflito: fica anônimo (histórico).
            }
            await coupons.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

        return await ListMineAsync(userId, cancellationToken);
    }

    /// <summary>
    /// Status de vários códigos (tela "meus cupons"): conhecidos voltam com
    /// dados do local/campanha e status claimed/redeemed/expired/paused, na
    /// ordem pedida; desconhecidos são omitidos. Máximo de
    /// <see cref="MaxStatusCodes"/> códigos; lista vazia é 400.
    /// </summary>
    public async Task<IReadOnlyList<CouponClaimResponse>> StatusAsync(
        CouponStatusRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Codes is null || request.Codes.Count == 0)
            throw new ValidationException("Informe ao menos um código (codes).");
        if (request.Codes.Count > MaxStatusCodes)
            throw new ValidationException($"No máximo {MaxStatusCodes} códigos por chamada.");

        var normalized = new List<string>();
        foreach (var raw in request.Codes)
        {
            var code = NormalizeCode(raw);
            if (code.Length > 0 && !normalized.Contains(code))
                normalized.Add(code);
        }
        if (normalized.Count == 0)
            return [];

        var claims = await coupons.ListClaimsByCodesAsync(normalized, cancellationToken);
        var byCode = claims.ToDictionary(c => c.Code);
        var now = NowUtc();
        return normalized
            .Where(byCode.ContainsKey)
            .Select(code =>
            {
                var claim = byCode[code];
                return ToClaimResponse(claim, claim.Campaign!, claim.ParkingLot!,
                    alreadyClaimed: false, now, forStatusList: true);
            })
            .ToList();
    }

    // ----- internos -----

    private record CampaignFields(string Title, string? Description, DateTime? StartsAt,
        DateTime EndsAt, int? UsageLimit, bool IsActive, int? PointsCost);

    private static CampaignFields ParseFields(UpsertCouponCampaignRequest request,
        bool isActiveDefault)
    {
        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Length < CouponCampaign.MinTitleLength)
            throw new ValidationException(
                $"O título do cupom deve ter pelo menos {CouponCampaign.MinTitleLength} caracteres.");
        if (title.Length > CouponCampaign.MaxTitleLength)
            throw new ValidationException(
                $"O título do cupom deve ter no máximo {CouponCampaign.MaxTitleLength} caracteres.");
        if (request.Description?.Trim() is { Length: > CouponCampaign.MaxDescriptionLength })
            throw new ValidationException(
                $"A descrição/regras do cupom deve ter no máximo {CouponCampaign.MaxDescriptionLength} caracteres.");
        if (request.EndsAt is null)
            throw new ValidationException("Informe o fim da campanha (endsAt).");
        if (request.UsageLimit is { } limit
            && (limit < CouponCampaign.MinUsageLimit || limit > CouponCampaign.MaxUsageLimit))
            throw new ValidationException(
                $"O limite de cupons (usageLimit) deve ser de {CouponCampaign.MinUsageLimit} a {CouponCampaign.MaxUsageLimit}, ou null para sem limite.");
        if (request.PointsCost is { } cost && cost != 0
            && (cost < CouponCampaign.MinPointsCost
                || cost > CouponCampaign.MaxPointsCost))
            throw new ValidationException(
                $"O custo em pontos (pointsCost) deve ser de {CouponCampaign.MinPointsCost} a {CouponCampaign.MaxPointsCost}, " +
                "ou null/0 para campanha normal, sem custo de pontos.");

        return new CampaignFields(
            title,
            string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            AsUtc(request.StartsAt),
            AsUtc(request.EndsAt)!.Value,
            request.UsageLimit,
            request.IsActive ?? isActiveDefault,
            // 0 é campanha normal, igual a null (gravado como null).
            request.PointsCost is > 0 ? request.PointsCost : null);
    }

    private static void ValidateWindow(CampaignFields fields, DateTime nowUtc)
    {
        if (fields.StartsAt is { } starts && starts >= fields.EndsAt)
            throw new ValidationException(
                "O início da campanha deve ser antes do fim (startsAt < endsAt).");
        // Campanha ativa precisa vencer no futuro (senão nasce expirada e
        // some do público sem explicação). Pausada pode ter endsAt passado:
        // é como o dono edita o título de uma campanha que já venceu.
        if (fields.IsActive && fields.EndsAt <= nowUtc)
            throw new ValidationException(
                "O fim da campanha (endsAt) deve ser no futuro para uma campanha ativa.");
    }

    private CouponCampaignResponse ToResponse(CouponCampaign campaign,
        CouponCampaignCounts? counts, DateTime nowUtc)
    {
        var claimed = counts?.ClaimedCount ?? 0;
        return new CouponCampaignResponse(
            campaign.Id, campaign.ParkingLotId, campaign.Title, campaign.Description,
            AsUtc(campaign.StartsAtUtc), AsUtc(campaign.EndsAtUtc)!.Value,
            campaign.UsageLimit, campaign.IsActive,
            claimed, counts?.RedeemedCount ?? 0,
            Remaining(campaign, claimed),
            CampaignStatus(campaign, claimed, nowUtc),
            AsUtc(campaign.CreatedAtUtc)!.Value, AsUtc(campaign.UpdatedAtUtc)!.Value,
            campaign.PointsCost, counts?.PointsIssued ?? 0);
    }

    /// <summary>Status calculado da campanha; precedência documentada no DTO.</summary>
    private static string CampaignStatus(CouponCampaign campaign, int claimedCount,
        DateTime nowUtc)
    {
        if (campaign.EndsAtUtc <= nowUtc) return "expired";
        if (!campaign.IsActive) return "paused";
        if (campaign.StartsAtUtc is { } starts && starts > nowUtc) return "scheduled";
        if (campaign.UsageLimit is { } limit && claimedCount >= limit) return "exhausted";
        return "active";
    }

    private static int? Remaining(CouponCampaign campaign, int claimedCount) =>
        campaign.UsageLimit is { } limit ? Math.Max(0, limit - claimedCount) : null;

    private static CouponClaimResponse ToClaimResponse(CouponClaim claim,
        CouponCampaign campaign, ParkingLot lot, bool alreadyClaimed, DateTime nowUtc,
        bool forStatusList)
    {
        // redeemed > expired > (paused, só no status em lote) > claimed. No
        // claim o contrato é claimed/redeemed/expired: campanha pausada
        // depois de pego continua "claimed" aqui e a tela de meus cupons
        // (status em lote) é quem mostra "paused".
        var status = claim.RedeemedAtUtc is not null ? "redeemed"
            : campaign.EndsAtUtc <= nowUtc ? "expired"
            : forStatusList && (!campaign.IsActive
                || (campaign.StartsAtUtc is { } starts && starts > nowUtc)) ? "paused"
            : "claimed";
        return new CouponClaimResponse(
            claim.Code, campaign.Id, lot.Id, lot.Name, campaign.Title,
            campaign.Description, AsUtc(campaign.EndsAtUtc)!.Value, status,
            AsUtc(claim.ClaimedAtUtc)!.Value, AsUtc(claim.RedeemedAtUtc),
            alreadyClaimed);
    }

    private static ValidateCouponResponse Validation(string status, string message,
        string code, ParkingLot lot, CouponCampaign? campaign, CouponClaim? claim) => new(
        status, message, code, campaign?.Id, lot.Id, lot.Name, campaign?.Title,
        claim is null ? null : AsUtc(claim.ClaimedAtUtc),
        claim?.RedeemedAtUtc is null ? null : AsUtc(claim.RedeemedAtUtc));

    /// <summary>Código novo MARE-XXXX-XXXX com RNG criptográfico.</summary>
    private static string GenerateCode()
    {
        Span<char> chars = stackalloc char[CouponClaim.CodeLength];
        "MARE-".AsSpan().CopyTo(chars);
        for (var i = 0; i < 8; i++)
        {
            if (i == 4) chars[9] = '-';
            chars[5 + i + (i >= 4 ? 1 : 0)] =
                CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        }
        return new string(chars);
    }

    /// <summary>
    /// Normaliza o código digitado: maiúsculas, sem espaços nem hífens;
    /// aceita com ou sem o prefixo MARE (só os 8 caracteres) e devolve no
    /// formato gravado MARE-XXXX-XXXX. Qualquer outra forma volta como
    /// digitada (normalizada) e simplesmente não é encontrada.
    /// </summary>
    public static string NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return string.Empty;
        var compact = new string(code.Trim().ToUpperInvariant()
            .Where(c => c is not (' ' or '-' or '\t')).ToArray());
        var body = compact.StartsWith("MARE", StringComparison.Ordinal)
            ? compact[4..]
            : compact;
        return body.Length == 8
            ? $"MARE-{body[..4]}-{body[4..]}"
            : compact;
    }

    /// <summary>
    /// Hash SHA-256 (hex) do token do aparelho — é só isso que vai ao banco,
    /// mesmo padrão do token de avaliação.
    /// </summary>
    private static string HashDeviceToken(string? deviceToken) =>
        DeviceTokenHash.Hash(deviceToken,
            "Token do aparelho inválido: envie o header X-Device-Token gerado pelo aplicativo.");

    /// <summary>
    /// Trava de plano da campanha: com pointsCost (recompensa) é
    /// recurso de pontos (Pro/Multi); sem custo, cupom comum (Plus ou
    /// acima). Vale para criar, editar e ativar — nunca para pegar
    /// (claim) nem validar cupom já existente.
    /// </summary>
    private Task RequirePlanForCampaignAsync(Guid ownerId, int? pointsCost,
        CancellationToken cancellationToken) =>
        planGate.RequireAsync(ownerId,
            pointsCost is > 0 ? PlanFeature.Points : PlanFeature.Coupons,
            cancellationToken);

    private async Task<ParkingLot> GetOwnedLotAsync(Guid ownerId, Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetByIdAsync(parkingLotId, cancellationToken);
        // 404 também quando é de outro dono: não confirma a existência.
        if (lot is null || !lot.IsActive || lot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");
        return lot;
    }

    private async Task<ParkingLot> GetActiveLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken) =>
        await parkingLots.GetActiveByIdAsync(parkingLotId, cancellationToken)
        ?? throw new NotFoundException("Local não encontrado.");

    private async Task<CouponCampaign> GetCampaignOfLotAsync(Guid parkingLotId,
        Guid campaignId, CancellationToken cancellationToken)
    {
        var campaign = await coupons.GetCampaignByIdAsync(campaignId, cancellationToken);
        if (campaign is null || campaign.ParkingLotId != parkingLotId)
            throw new NotFoundException("Campanha não encontrada.");
        return campaign;
    }

    /// <summary>Instante como UTC para o JSON sair com Z (banco pode devolver Unspecified).</summary>
    private static DateTime? AsUtc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Utc } utc => utc,
        { Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
        { } unspecified => DateTime.SpecifyKind(unspecified, DateTimeKind.Utc),
    };

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
