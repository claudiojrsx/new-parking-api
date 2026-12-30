using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Pontos e fidelidade da Maré: saldo, histórico (livro-razão) e
/// recompensas disponíveis da conta (GET /me/points), mais o crédito e o
/// débito que o fluxo de cupons dispara.
///
/// Regras da v1:
/// - Ganhar: cupom vinculado a uma conta validado/resgatado pelo dono
///   rende <see cref="PointTransaction.EarnPointsPerRedeemedCoupon"/>
///   (+10) pontos, uma vez por claim — o índice único filtrado dos earn
///   no banco garante o dedupe mesmo em corrida; revalidar
///   (alreadyUsed) não credita de novo e cupom anônimo usado não gera
///   ponto nenhum. Vale também para cupom-recompensa usado depois.
/// - Ganhar também: pedido da comanda digital entregue pelo dono rende
///   os mesmos +10, uma vez por pedido (índice único filtrado sobre
///   MenuOrderId) — quem pede no próprio local não ganha (a comanda nem
///   aceita pedido do dono).
/// - Gastar: campanha com pointsCost é recompensa; pegar logado debita
///   o custo na mesma transação do claim. Sem saldo é 400 dizendo
///   quantos faltam e nada é debitado nem pego. Sem reembolso
///   automático se a recompensa expirar sem uso (decisão da v1).
/// - Concorrência: crédito e débito travam a linha do usuário dentro da
///   transação (depois do lock da campanha, sempre nessa ordem, nos
///   dois providers) e relêem o saldo já atualizado de quem estava na
///   frente — N trocas simultâneas com saldo para uma só resultam em
///   um sucesso e saldo nunca negativo (check constraint no banco é a
///   última rede). O saldo materializado (User.PointsBalance) e o
///   lançamento no livro andam na mesma transação: ou os dois, ou nada.
/// </summary>
public class PointsService(
    IPointsRepository points,
    ICouponRepository coupons,
    IUserRepository users,
    TimeProvider timeProvider)
{
    /// <summary>Teto do histórico em GET /me/points (recentes primeiro).</summary>
    public const int MaxTransactionsListed = 100;

    /// <summary>
    /// Saldo + histórico recente + recompensas pegáveis agora
    /// (GET /me/points). Recompensa esgotada (limite de pegos atingido)
    /// fica fora da lista; remaining null = sem limite.
    /// </summary>
    public async Task<MyPointsResponse> GetMineAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var transactions = await points.ListByUserAsync(
            userId, MaxTransactionsListed, cancellationToken);
        var rewards = await ListRewardsAsync(userId, cancellationToken);
        return new MyPointsResponse(
            user.PointsBalance,
            transactions.Select(ToResponse).ToList(),
            rewards);
    }

    /// <summary>Saldo + histórico completo, para a exportação da conta.</summary>
    public async Task<PointsExportResponse> ExportAsync(User user,
        CancellationToken cancellationToken = default)
    {
        var transactions = await points.ListByUserAsync(
            user.Id, take: null, cancellationToken);
        return new PointsExportResponse(
            user.PointsBalance, transactions.Select(ToResponse).ToList());
    }

    /// <summary>
    /// Credita os +10 de um cupom vinculado que acabou de ser
    /// resgatado. Chamado pelo CouponService DENTRO da transação da
    /// validação (depois do lock da campanha): trava a linha do usuário,
    /// relê o saldo, credita e lança o earn — quem chama grava tudo
    /// junto (resgate + saldo + lançamento atômicos). Devolve as
    /// informações para o aviso pointsEarned pós-commit, ou null se a
    /// conta sumiu no meio do caminho (excluída em corrida: o resgate
    /// vale, o ponto não tem para onde ir).
    /// </summary>
    public async Task<PointsEarnedInfo?> EarnForRedeemedClaimAsync(
        CouponClaim claim, CouponCampaign campaign, ParkingLot lot, DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (claim.UserId is not { } userId)
            return null; // cupom anônimo não gera ponto

        if (!await points.LockUserAsync(userId, cancellationToken))
            return null;
        var user = await points.ReloadUserAsync(userId, cancellationToken);
        if (user is null)
            return null;

        var earned = PointTransaction.EarnPointsPerRedeemedCoupon;
        user.CreditPoints(earned);
        // Via DbSet, não só pela navegação (lição dos horários).
        points.Add(PointTransaction.Earn(
            userId, earned, $"Cupom usado em {lot.Name}",
            lot.Id, lot.Name, campaign.Id, claim.Id, nowUtc));

        return new PointsEarnedInfo(userId, lot.Id, lot.Name, lot.OwnerId,
            earned, user.PointsBalance,
            NotificationService.PointsEarnedDedupeKey(claim.Id),
            "pelo cupom usado");
    }

    /// <summary>
    /// Credita os +10 de um pedido da comanda digital que o dono acabou
    /// de marcar como entregue. Chamado pelo MenuOrderService DENTRO da
    /// transação da entrega (depois do lock do local): trava a linha do
    /// cliente, relê o saldo, credita e lança o earn — entrega + saldo
    /// + lançamento atômicos, e o índice único por pedido impede
    /// crédito dobrado. Devolve as informações para o aviso
    /// pointsEarned pós-commit, ou null se a conta sumiu no caminho.
    /// </summary>
    public async Task<PointsEarnedInfo?> EarnForDeliveredMenuOrderAsync(
        MenuOrder order, ParkingLot lot, DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (order.UserId == lot.OwnerId)
            return null; // dono não ganha ponto no próprio local
        if (!await points.LockUserAsync(order.UserId, cancellationToken))
            return null;
        var user = await points.ReloadUserAsync(order.UserId, cancellationToken);
        if (user is null)
            return null;

        var earned = PointTransaction.EarnPointsPerDeliveredMenuOrder;
        user.CreditPoints(earned);
        // Via DbSet, não só pela navegação (lição dos horários).
        points.Add(PointTransaction.EarnForMenuOrder(
            order.UserId, earned, $"Pedido entregue em {lot.Name}",
            lot.Id, lot.Name, order.Id, nowUtc));

        return new PointsEarnedInfo(order.UserId, lot.Id, lot.Name,
            lot.OwnerId, earned, user.PointsBalance,
            $"pointsEarned:menuOrder:{order.Id}",
            "pelo pedido entregue");
    }

    /// <summary>
    /// Debita o custo de uma recompensa que está sendo pega. Chamado
    /// pelo CouponService DENTRO da transação do claim (depois do lock
    /// da campanha, com o claim já criado): trava a linha do usuário,
    /// relê o saldo e, se não cobre o custo, lança 400 com os números
    /// reais (a transação inteira desfaz: nem débito, nem cupom). Com
    /// saldo, debita e lança o spend — quem chama grava tudo junto.
    /// Devolve o saldo novo, para o pointsChanged pós-commit.
    /// </summary>
    public async Task<int> SpendForRewardClaimAsync(Guid userId, CouponClaim claim,
        CouponCampaign campaign, ParkingLot lot, DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var cost = campaign.PointsCost
            ?? throw new InvalidOperationException(
                "SpendForRewardClaimAsync só vale para campanha-recompensa.");

        if (!await points.LockUserAsync(userId, cancellationToken))
            throw new InvalidCredentialsException(
                "Sua sessão não é mais válida. Entre novamente.");
        var user = await points.ReloadUserAsync(userId, cancellationToken)
            ?? throw new InvalidCredentialsException(
                "Sua sessão não é mais válida. Entre novamente.");

        if (user.PointsBalance < cost)
            throw new ValidationException(
                $"Você tem {user.PointsBalance} pontos e esta recompensa custa {cost}. " +
                $"Faltam {cost - user.PointsBalance} pontos.");

        user.DebitPoints(cost);
        // Via DbSet, não só pela navegação (lição dos horários).
        points.Add(PointTransaction.Spend(
            userId, cost, $"Recompensa \"{campaign.Title}\" em {lot.Name}",
            lot.Id, lot.Name, campaign.Id, claim.Id, nowUtc));
        return user.PointsBalance;
    }

    private async Task<IReadOnlyList<PointRewardResponse>> ListRewardsAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var campaigns = await points.ListRewardCampaignsAsync(
            NowUtc(), cancellationToken);
        if (campaigns.Count == 0)
            return [];
        // Um cupom por conta por campanha: recompensa que a conta já
        // trocou (pegou, usou ou expirou) não volta para a lista —
        // senão ela aparece como trocável de novo sem ser.
        var claimedCampaignIds = (await coupons.ListClaimsByUserAsync(
                userId, cancellationToken))
            .Select(claim => claim.CampaignId)
            .ToHashSet();
        campaigns = campaigns
            .Where(campaign => !claimedCampaignIds.Contains(campaign.Id))
            .ToList();
        if (campaigns.Count == 0)
            return [];
        var counts = await coupons.CountsByCampaignsAsync(
            campaigns.Select(c => c.Id).ToList(), cancellationToken);
        return campaigns
            .Select(campaign =>
            {
                var claimed = counts.GetValueOrDefault(campaign.Id)?.ClaimedCount ?? 0;
                int? remaining = campaign.UsageLimit is { } limit
                    ? Math.Max(0, limit - claimed)
                    : null;
                return (Campaign: campaign, Remaining: remaining);
            })
            // Esgotada fica fora: recompensa listada é pegável agora.
            .Where(r => r.Remaining != 0)
            .Select(r => new PointRewardResponse(
                r.Campaign.Id, r.Campaign.Title, r.Campaign.Description,
                r.Campaign.PointsCost!.Value, r.Campaign.ParkingLotId,
                r.Campaign.ParkingLot?.Name ?? string.Empty,
                AsUtc(r.Campaign.EndsAtUtc), r.Remaining))
            .ToList();
    }

    private static PointTransactionResponse ToResponse(PointTransaction transaction) => new(
        transaction.Id, transaction.Type, transaction.Points,
        transaction.Description, transaction.PlaceName,
        AsUtc(transaction.CreatedAtUtc));

    private async Task<User> GetUserOrThrowAsync(Guid userId,
        CancellationToken cancellationToken) =>
        await users.GetByIdAsync(userId, cancellationToken)
        ?? throw new InvalidCredentialsException(
            "Sua sessão não é mais válida. Entre novamente.");

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}

/// <summary>
/// Ganho de pontos confirmado (cupom validado ou pedido da comanda
/// entregue), para o aviso pointsEarned
/// e o pointsChanged (tempo real) serem emitidos depois do commit da
/// transação (aviso/push nunca desfazem o resgate — mesmo padrão dos
/// outros avisos da central). NewBalance é o saldo já com o crédito.
/// </summary>
public record PointsEarnedInfo(Guid UserId, Guid PlaceId, string PlaceName,
    Guid PlaceOwnerId, int Points, int NewBalance, string DedupeKey,
    string ReasonText);
