using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Freio de tentativas de validação da comanda: código curto errado ou
/// QR inválido contam por conta+local; 10 falhas em 15 minutos travam
/// novas tentativas por 15 minutos (o código tem 6 caracteres — sem
/// freio, força bruta online seria viável). Em memória de propósito:
/// é proteção contra abuso, não dado de negócio; reiniciar a API zera
/// as contagens (aceitável na v1, instância única). Singleton.
/// </summary>
public class MenuOrderAttemptLimiter(TimeProvider timeProvider)
{
    public const int MaxFailures = 10;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<(Guid UserId, Guid PlaceId),
        (int Failures, DateTime WindowStartUtc)> _attempts = new();

    /// <summary>True se a conta estourou o freio neste local agora.</summary>
    public bool IsBlocked(Guid userId, Guid placeId)
    {
        if (!_attempts.TryGetValue((userId, placeId), out var entry))
            return false;
        if (timeProvider.GetUtcNow().UtcDateTime - entry.WindowStartUtc >= Window)
        {
            _attempts.TryRemove((userId, placeId), out _);
            return false;
        }
        return entry.Failures >= MaxFailures;
    }

    public void RegisterFailure(Guid userId, Guid placeId)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        _attempts.AddOrUpdate((userId, placeId),
            _ => (1, now),
            (_, entry) => now - entry.WindowStartUtc >= Window
                ? (1, now)
                : (entry.Failures + 1, entry.WindowStartUtc));
    }

    public void RegisterSuccess(Guid userId, Guid placeId) =>
        _attempts.TryRemove((userId, placeId), out _);
}

/// <summary>
/// Comanda digital: pedido pelo cardápio com validação de presença no
/// local, adicionais por item, estoque finito opcional, Pix MANUAL
/// sem PSP e divisão da conta. Só tipos com comida (quiosque, bar,
/// pizzaria, café,
/// sorveteria e padaria); estacionamento, estúdio de beleza e
/// perfumaria ficam fora — na
/// área do dono é 400 em português, no público é 404, como o cardápio.
///
/// Plano: recurso Pro/Multi do dono (planFeatures.menuOrdering).
/// Ligar, configurar (modo, validade, código, mesas) e ACEITAR pedido
/// exige Pro (403 nomeando o Pro); desligar/pausar, listar, excluir/
/// desativar mesa, recusar/cancelar e concluir pedido já aceito
/// (pronto/entregue) é sempre permitido — grandfather: dono que caiu
/// de plano não fica com pedido preso, mas pedido NOVO só entra com
/// dono Pro/Multi (estado público vira unavailableReason "plan") e o
/// cardápio em si continua sem trava nenhuma.
///
/// Validação de presença (cliente logado): código curto do local
/// (6 caracteres, guardado com hash PBKDF2; validade até trocar ou as
/// horas configuradas), QR da mesa (token opaco de 32 bytes, guardado
/// com hash SHA-256; regenerar/desativar/excluir revoga) ou reserva de
/// mesa confirmada valendo agora (começa em até 30 min e ainda não
/// terminou — libera automaticamente, sem código). Sucesso abre sessão
/// de 4 horas (conta+local+mesa); a cada pedido o servidor reconfere
/// sessão, modo atual e código/token atual — trocar o código, girar o
/// QR ou desativar a mesa derruba a sessão na hora. Tentativa errada
/// tem freio por conta+local (MenuOrderAttemptLimiter).
///
/// Pedido: itens disponíveis do cardápio com preço maior que zero
/// (item "consultar", preço 0, NÃO entra — erro claro para acertar com
/// o atendente), adicionais conferidos grupo a grupo (obrigatório/
/// min/max, opção do próprio item e disponível; unitPrice = base +
/// deltas), snapshot de nome/preço/adicionais, tetos de 30 linhas, 20
/// por item e 100 no total; anti-spam de 3 pedidos em aberto e 10 por
/// hora por conta+local. Estoque finito baixa na criação com lock das
/// linhas dos itens em ordem de id (além do lock do local) — nunca
/// vende além nem fica negativo; cancelar/recusar devolve uma única
/// vez (flag StockSettled), entregue não devolve. Dono não pede no
/// próprio local. Status: received → accepted → ready → delivered;
/// recusar (motivo) de received/accepted; cliente cancela só em
/// received; dono cancela de qualquer aberto. Transição inválida é
/// 400 dizendo a situação atual.
///
/// Pagamento Pix MANUAL (sem PSP/webhook): pixMode off/optional/
/// required por local; pedido Pix congela snapshot de chave/nome/
/// cidade/valor/txid e o copia-e-cola (EMV/BR Code com CRC) nasce
/// desse snapshot. Cliente avisa que pagou (claim-paid), dono confere
/// no banco dele e confirma (confirm) ou marca estorno feito por
/// fora (refund-manual). Cancelar/recusar com pagamento avisado/
/// confirmado é permitido e acende refundPending até o dono marcar o
/// estorno. Divisão: cliente divide em 2–20 partes de centavos exatos
/// (resto nos primeiros), cada parte com Pix próprio quando
/// configurado; status do pedido derivado das partes. A chave Pix
/// nunca vai para log nem volta inteira na API (só mascarada).
///
/// Avisos reusam a central (categoria reservations, mesma preferência)
/// + SignalR (notificationCreated e menuOrderChanged para os dois
/// lados) + Web Push, sempre depois do commit. Métrica menuOrder
/// registrada pelo servidor no pedido. Pedido entregue rende +10
/// pontos ao cliente pelo livro-razão (dedupe por pedido), com aviso
/// pointsEarned e pointsChanged pós-commit.
/// </summary>
public class MenuOrderService(
    IMenuOrderRepository menuOrders,
    IParkingLotRepository parkingLots,
    IParkingLotEventRepository events,
    IUserRepository users,
    NotificationService notificationService,
    PointsService pointsService,
    IRealtimeNotifier realtime,
    PlanGate planGate,
    MenuOrderAttemptLimiter attemptLimiter,
    TimeProvider timeProvider)
{
    /// <summary>Duração da sessão de validação de presença.</summary>
    public static readonly TimeSpan ValidationLifetime = TimeSpan.FromHours(4);
    /// <summary>Teto de linhas distintas por pedido.</summary>
    public const int MaxOrderLines = 30;
    /// <summary>Teto da quantidade total (soma das linhas) por pedido.</summary>
    public const int MaxOrderTotalQuantity = 100;
    /// <summary>Pedidos em aberto por conta+local (anti-spam).</summary>
    public const int MaxOpenOrdersPerCustomer = 3;
    /// <summary>Pedidos por hora por conta+local (anti-spam).</summary>
    public const int MaxOrdersPerHourPerCustomer = 10;
    /// <summary>Teto da lista do cliente (recentes primeiro).</summary>
    public const int MaxMineListed = 100;

    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 6;
    private const int CodeHashIterations = 50_000;

    private static readonly TimeZoneInfo SaoPauloTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>Tipos que podem ter comanda digital (comida/bebida; perfumaria fora).</summary>
    public static bool IsFoodType(PlaceType type) => type is
        PlaceType.BeachKiosk or PlaceType.Bar or PlaceType.Pizzeria
        or PlaceType.Cafe or PlaceType.IceCreamShop or PlaceType.Bakery
        or PlaceType.Steakhouse;

    // ----- dono: configuração -----

    /// <summary>Configuração atual (sem linha no banco = desligado, modo both).</summary>
    public async Task<MenuOrderSettingsResponse> GetSettingsAsync(
        Guid ownerId, Guid placeId, CancellationToken cancellationToken = default)
    {
        await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var settings = await menuOrders.GetSettingsAsync(placeId, cancellationToken);
        return ToSettingsResponse(settings);
    }

    /// <summary>
    /// Liga/desliga e configura a comanda. Ligar e configurar (modo ou
    /// validade) exige Pro; desligar/pausar e manter como está é sempre
    /// permitido. codeValidHours omitido preserva o atual.
    /// </summary>
    public async Task<MenuOrderSettingsResponse> UpdateSettingsAsync(
        Guid ownerId, Guid placeId, UpdateMenuOrderSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Enabled is null)
            throw new ValidationException(
                "Informe se os pedidos pelo cardápio estão ligados " +
                "(enabled: true ou false).");
        var mode = ParseValidationMode(request.ValidationMode);
        if (request.CodeValidHours is { } hours
            && hours is < MenuOrderSettings.MinCodeValidHours
                or > MenuOrderSettings.MaxCodeValidHours)
            throw new ValidationException(
                $"A validade do código (codeValidHours) deve ser de " +
                $"{MenuOrderSettings.MinCodeValidHours} a " +
                $"{MenuOrderSettings.MaxCodeValidHours} horas.");
        var requestedPixMode = request.PixMode is null
            ? null
            : ParsePixMode(request.PixMode);

        await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var settings = await menuOrders.GetSettingsAsync(placeId, cancellationToken);
        var currentEnabled = settings?.Enabled ?? false;
        var currentMode = settings?.ValidationMode
            ?? MenuOrderValidationModes.Both;
        var currentHours = settings?.CodeValidHours;
        var newHours = request.CodeValidHours ?? currentHours;

        // Pix resolvido: omitido preserva; limpar é explícito
        // (clearPixKey ou pixKey vazia; nome/cidade vazios limpam).
        var pix = ResolvePixSettings(settings, request, requestedPixMode);
        var pixChanged = pix.Mode != (settings?.PixMode ?? MenuOrderPixModes.Off)
            || pix.Key != settings?.PixKey
            || pix.ReceiverName != settings?.PixReceiverName
            || pix.ReceiverCity != settings?.PixReceiverCity;

        var enabledChanged = request.Enabled.Value != currentEnabled;
        var modeChanged = mode != currentMode;
        var hoursChanged = newHours != currentHours;
        // Ligar ou configurar exige Pro; só desligar (ou nada mudar) é
        // sempre permitido, mesmo sem plano. Idem Pix: configurar/
        // manter ligado com mudança exige Pro; desligar ou limpar a
        // chave é sempre permitido (pausar nunca fica preso no plano).
        if ((request.Enabled.Value && (enabledChanged || modeChanged || hoursChanged))
            || modeChanged || hoursChanged
            || (pixChanged && pix.Mode != MenuOrderPixModes.Off))
            await planGate.RequireAsync(ownerId, PlanFeature.MenuOrdering,
                cancellationToken);

        var now = NowUtc();
        if (settings is null)
        {
            settings = MenuOrderSettings.Create(placeId, now);
            menuOrders.AddSettings(settings);
        }
        settings.Update(request.Enabled.Value, mode, newHours, now);
        settings.UpdatePix(pix.Mode, pix.Key, pix.ReceiverName,
            pix.ReceiverCity, now);
        await menuOrders.SaveChangesAsync(cancellationToken);
        return ToSettingsResponse(settings);
    }

    private record ResolvedPix(string Mode, string? Key,
        string? ReceiverName, string? ReceiverCity);

    /// <summary>
    /// Resolve o estado final do Pix a partir do pedido do dono e
    /// valida: chave por formato (PixKey, sem repetir o valor em
    /// erro), nome/cidade com texto que sobrevive à normalização do
    /// payload, e modo ligado exigindo os três. Limpar a chave com o
    /// modo ligado é recusado nomeando a saída (desligar junto).
    /// </summary>
    private static ResolvedPix ResolvePixSettings(
        MenuOrderSettings? settings, UpdateMenuOrderSettingsRequest request,
        string? requestedPixMode)
    {
        var mode = requestedPixMode
            ?? settings?.PixMode ?? MenuOrderPixModes.Off;

        string? key;
        var clearingKey = request.ClearPixKey == true
            || (request.PixKey is not null
                && string.IsNullOrWhiteSpace(request.PixKey));
        if (request.ClearPixKey == true
            && !string.IsNullOrWhiteSpace(request.PixKey))
            throw new ValidationException(
                "Informe a chave Pix nova OU limpe a atual " +
                "(clearPixKey), não os dois.");
        if (clearingKey)
            key = null;
        else if (request.PixKey is not null)
            key = PixKey.TryNormalize(request.PixKey)
                ?? throw new ValidationException(
                    "Chave Pix inválida. Confira o formato: e-mail, " +
                    "telefone com +55 e DDD (ex.: +5513992140115), CPF, " +
                    "CNPJ ou chave aleatória.");
        else
            key = settings?.PixKey;

        var name = ResolveReceiverText(request.PixReceiverName,
            settings?.PixReceiverName, "nome do recebedor Pix",
            MenuOrderSettings.MaxPixReceiverNameLength, 25);
        var city = ResolveReceiverText(request.PixReceiverCity,
            settings?.PixReceiverCity, "cidade do recebedor Pix",
            MenuOrderSettings.MaxPixReceiverCityLength, 15);

        if (mode != MenuOrderPixModes.Off)
        {
            var missing = new List<string>();
            if (key is null) missing.Add("a chave Pix");
            if (name is null) missing.Add("o nome do recebedor");
            if (city is null) missing.Add("a cidade do recebedor");
            if (missing.Count > 0)
                throw new ValidationException(
                    "Para ligar o Pix, informe " +
                    string.Join(", ", missing) +
                    ". Para apagar a chave, desligue o Pix (pixMode: " +
                    "\"off\") junto.");
        }
        return new ResolvedPix(mode, key, name, city);
    }

    private static string? ResolveReceiverText(string? requested,
        string? current, string what, int maxLength, int payloadLength)
    {
        if (requested is null)
            return current;
        var trimmed = requested.Trim();
        if (trimmed.Length == 0)
            return null;
        if (trimmed.Length > maxLength)
            throw new ValidationException(
                $"O campo {what} deve ter no máximo {maxLength} caracteres.");
        if (trimmed.Any(char.IsControl))
            throw new ValidationException(
                $"O campo {what} contém caracteres de controle não permitidos.");
        // Nome/cidade que viram vazio na normalização do payload
        // (só símbolos) gerariam copia-e-cola recusado pelo banco.
        if (PixPayload.NormalizeReceiverText(trimmed, payloadLength).Length == 0)
            throw new ValidationException(
                $"O campo {what} precisa ter letras ou números.");
        return trimmed;
    }

    private static string ParsePixMode(string? pixMode)
    {
        var trimmed = pixMode?.Trim();
        var match = MenuOrderPixModes.All.FirstOrDefault(
            m => string.Equals(m, trimmed, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ValidationException(
            "Informe o modo Pix (pixMode): off, optional ou required.");
    }

    /// <summary>
    /// Gera/troca o código curto do local (exige Pro). O código em claro
    /// só aparece nesta resposta; o banco guarda o hash. Trocar
    /// invalida o código anterior e as sessões abertas com ele.
    /// </summary>
    public async Task<MenuOrderCodeResponse> RegenerateCodeAsync(
        Guid ownerId, Guid placeId, CancellationToken cancellationToken = default)
    {
        await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        await planGate.RequireAsync(ownerId, PlanFeature.MenuOrdering,
            cancellationToken);
        var now = NowUtc();
        var settings = await menuOrders.GetSettingsAsync(placeId, cancellationToken);
        if (settings is null)
        {
            settings = MenuOrderSettings.Create(placeId, now);
            menuOrders.AddSettings(settings);
        }
        var code = GenerateCode();
        settings.SetCode(HashCode(placeId, code), now);
        await menuOrders.SaveChangesAsync(cancellationToken);
        return new MenuOrderCodeResponse(code,
            OwnerAccess.AsUtc(settings.CodeExpiresAtUtc));
    }

    // ----- dono: mesas -----

    public async Task<MenuOrderTableListResponse> ListTablesAsync(
        Guid ownerId, Guid placeId, CancellationToken cancellationToken = default)
    {
        await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var tables = await menuOrders.ListTablesAsync(placeId, cancellationToken);
        return new MenuOrderTableListResponse(
            tables.Select(ToTableResponse).ToList());
    }

    /// <summary>Cria mesa com token de QR novo (exige Pro; teto de 100).</summary>
    public async Task<MenuOrderTableTokenResponse> CreateTableAsync(
        Guid ownerId, Guid placeId, CreateMenuOrderTableRequest request,
        CancellationToken cancellationToken = default)
    {
        await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        await planGate.RequireAsync(ownerId, PlanFeature.MenuOrdering,
            cancellationToken);
        if (await menuOrders.CountTablesAsync(placeId, cancellationToken)
            >= MenuOrderTable.MaxTablesPerPlace)
            throw new ValidationException(
                $"Este local já tem o máximo de " +
                $"{MenuOrderTable.MaxTablesPerPlace} mesas cadastradas.");
        var token = GenerateTableToken();
        var table = MenuOrderTable.Create(placeId, request.Name ?? string.Empty,
            HashToken(token), NowUtc());
        menuOrders.AddTable(table);
        await menuOrders.SaveChangesAsync(cancellationToken);
        return ToTableTokenResponse(placeId, table, token);
    }

    /// <summary>
    /// Renomeia e/ou ativa/desativa a mesa. Desativar é sempre
    /// permitido; renomear ou reativar exige Pro.
    /// </summary>
    public async Task<MenuOrderTableResponse> UpdateTableAsync(
        Guid ownerId, Guid placeId, Guid tableId,
        UpdateMenuOrderTableRequest request,
        CancellationToken cancellationToken = default)
    {
        await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var table = await GetOwnedTableAsync(placeId, tableId, cancellationToken);
        var nameChanged = request.Name is not null
            && request.Name.Trim() != table.Name;
        var reactivating = request.IsActive == true && !table.IsActive;
        if (nameChanged || reactivating)
            await planGate.RequireAsync(ownerId, PlanFeature.MenuOrdering,
                cancellationToken);
        var now = NowUtc();
        if (request.Name is not null)
            table.Rename(request.Name, now);
        if (request.IsActive is { } isActive)
            table.SetActive(isActive, now);
        await menuOrders.SaveChangesAsync(cancellationToken);
        return ToTableResponse(table);
    }

    /// <summary>
    /// Exclui a mesa (sempre permitido): o QR dela morre e as sessões
    /// de validação abertas nela caem junto. Pedidos já feitos ficam,
    /// com o nome da mesa congelado.
    /// </summary>
    public async Task DeleteTableAsync(Guid ownerId, Guid placeId, Guid tableId,
        CancellationToken cancellationToken = default)
    {
        await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var table = await GetOwnedTableAsync(placeId, tableId, cancellationToken);
        await menuOrders.RemoveValidationsOfTableAsync(tableId, cancellationToken);
        menuOrders.RemoveTable(table);
        await menuOrders.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Regenera o token do QR da mesa (exige Pro): o QR antigo deixa de
    /// validar na hora, inclusive sessões abertas com ele. O token novo
    /// só aparece nesta resposta.
    /// </summary>
    public async Task<MenuOrderTableTokenResponse> RegenerateTableTokenAsync(
        Guid ownerId, Guid placeId, Guid tableId,
        CancellationToken cancellationToken = default)
    {
        await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var table = await GetOwnedTableAsync(placeId, tableId, cancellationToken);
        await planGate.RequireAsync(ownerId, PlanFeature.MenuOrdering,
            cancellationToken);
        var token = GenerateTableToken();
        table.SetTokenHash(HashToken(token), NowUtc());
        await menuOrders.SaveChangesAsync(cancellationToken);
        return ToTableTokenResponse(placeId, table, token);
    }

    // ----- dono: fila e decisões -----

    /// <summary>
    /// Pedidos do local (com customerName). Sem date: fila aberta de
    /// qualquer dia + finalizados de hoje (dia de São Paulo); com
    /// date=YYYY-MM-DD: só aquele dia. status filtra por cima (código
    /// inválido é 400). Abertos vêm primeiro, mais antigos na frente
    /// (ordem da fila); finalizados depois, recentes primeiro.
    /// </summary>
    public async Task<MenuOrderListResponse> ListForOwnerAsync(
        Guid ownerId, Guid placeId, string? status, string? date,
        CancellationToken cancellationToken = default)
    {
        await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var statusFilter = ParseStatusFilter(status);
        var dateRange = ParseDateFilter(date);
        var rows = await menuOrders.ListOrdersByLotAsync(placeId, cancellationToken);

        IEnumerable<MenuOrder> filtered = rows;
        if (dateRange is { } range)
        {
            filtered = filtered.Where(o =>
                o.CreatedAtUtc >= range.FromUtc && o.CreatedAtUtc < range.ToUtc);
        }
        else
        {
            var today = TodayRangeUtc();
            filtered = filtered.Where(o =>
                MenuOrder.OpenStatuses.Contains(o.Status)
                || (o.CreatedAtUtc >= today.FromUtc
                    && o.CreatedAtUtc < today.ToUtc));
        }
        if (statusFilter is not null)
            filtered = filtered.Where(o => o.Status == statusFilter);

        var items = OrderQueueFirst(filtered.ToList())
            .Select(o => ToResponse(o, o.User?.Name, o.User?.AvatarUrl))
            .ToList();
        return new MenuOrderListResponse(items);
    }

    /// <summary>Dono aceita o pedido (exige Pro). Outro dono/pedido de outro local: 404.</summary>
    public Task<MenuOrderResponse> AcceptAsync(Guid ownerId, Guid placeId,
        Guid orderId, CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, orderId, Decision.Accept, null,
            cancellationToken);

    /// <summary>Dono marca pronto (sempre permitido).</summary>
    public Task<MenuOrderResponse> MarkReadyAsync(Guid ownerId, Guid placeId,
        Guid orderId, CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, orderId, Decision.Ready, null,
            cancellationToken);

    /// <summary>Dono marca entregue (sempre permitido; rende +10 pontos ao cliente).</summary>
    public Task<MenuOrderResponse> DeliverAsync(Guid ownerId, Guid placeId,
        Guid orderId, CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, orderId, Decision.Deliver, null,
            cancellationToken);

    /// <summary>Dono recusa com motivo obrigatório (sempre permitido).</summary>
    public Task<MenuOrderResponse> RejectAsync(Guid ownerId, Guid placeId,
        Guid orderId, MenuOrderReasonRequest request,
        CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, orderId, Decision.Reject, request.Reason,
            cancellationToken);

    /// <summary>Dono cancela pedido aberto, motivo opcional (sempre permitido).</summary>
    public Task<MenuOrderResponse> CancelByOwnerAsync(Guid ownerId, Guid placeId,
        Guid orderId, MenuOrderReasonRequest request,
        CancellationToken cancellationToken = default) =>
        DecideAsync(ownerId, placeId, orderId, Decision.Cancel, request.Reason,
            cancellationToken);

    private enum Decision { Accept, Ready, Deliver, Reject, Cancel }

    private async Task<MenuOrderResponse> DecideAsync(Guid ownerId, Guid placeId,
        Guid orderId, Decision decision, string? reason,
        CancellationToken cancellationToken)
    {
        var lot = await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var order = await menuOrders.GetOrderAsync(orderId, cancellationToken);
        if (order is null || order.ParkingLotId != placeId)
            throw new NotFoundException("Pedido não encontrado.");
        // Aceitar é o ato que consome o recurso: exige Pro. Concluir,
        // recusar e cancelar pedido já existente é sempre permitido
        // (grandfather — ninguém fica com comanda presa).
        if (decision == Decision.Accept)
            await planGate.RequireAsync(ownerId, PlanFeature.MenuOrdering,
                cancellationToken);

        PointsEarnedInfo? earned = null;
        await menuOrders.InTransactionAsync(async () =>
        {
            // Mesmo lock dos pedidos: decisões simultâneas serializam e
            // a segunda relê o estado já decidido (400, sem sobrescrever).
            await menuOrders.LockLotAsync(placeId, cancellationToken);
            await menuOrders.ReloadOrderAsync(order, cancellationToken);
            var now = NowUtc();
            switch (decision)
            {
                case Decision.Accept: order.Accept(now); break;
                case Decision.Ready: order.MarkReady(now); break;
                case Decision.Deliver:
                    order.Deliver(now);
                    // Entregue não devolve estoque: baixa definitiva.
                    order.MarkStockSettled();
                    // +10 pontos na mesma transação da entrega (dedupe
                    // por pedido no livro-razão).
                    earned = await pointsService.EarnForDeliveredMenuOrderAsync(
                        order, lot, now, cancellationToken);
                    break;
                case Decision.Reject:
                    order.Reject(reason, now);
                    await ReturnStockAsync(order, now, cancellationToken);
                    break;
                case Decision.Cancel:
                    order.CancelByOwner(reason, now);
                    await ReturnStockAsync(order, now, cancellationToken);
                    break;
            }
            await menuOrders.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

        // Avisos depois do commit: aviso nunca desfaz a decisão.
        switch (decision)
        {
            case Decision.Accept:
                await notificationService.NotifyMenuOrderAcceptedAsync(
                    order, lot, cancellationToken);
                break;
            case Decision.Ready:
                await notificationService.NotifyMenuOrderReadyAsync(
                    order, lot, cancellationToken);
                break;
            case Decision.Deliver:
                await notificationService.NotifyMenuOrderDeliveredAsync(
                    order, lot, cancellationToken);
                if (earned is not null)
                {
                    await notificationService.NotifyPointsEarnedAsync(
                        earned, cancellationToken);
                    await realtime.NotifyPointsChangedAsync(earned.UserId,
                        new PointsChangedPayload(earned.NewBalance),
                        cancellationToken);
                }
                break;
            case Decision.Reject:
                await notificationService.NotifyMenuOrderRejectedAsync(
                    order, lot, order.StatusReason, cancellationToken);
                break;
            case Decision.Cancel:
                await notificationService.NotifyMenuOrderCancelledByOwnerAsync(
                    order, lot, order.StatusReason, cancellationToken);
                break;
        }
        await PushOrderChangedAsync(order, lot.OwnerId, cancellationToken);
        return ToResponse(order, order.User?.Name, order.User?.AvatarUrl);
    }

    // ----- público/cliente -----

    /// <summary>
    /// Estado público da comanda (sem login, sem vazar código/token).
    /// Local inexistente/inativo/não aprovado ou sem comida: 404.
    /// </summary>
    public async Task<PublicMenuOrderingResponse> GetPublicStateAsync(
        Guid placeId, CancellationToken cancellationToken = default)
    {
        var lot = await GetPublicFoodLotAsync(placeId, cancellationToken);
        var settings = await menuOrders.GetSettingsAsync(placeId, cancellationToken);
        var mode = settings?.ValidationMode ?? MenuOrderValidationModes.Both;
        var tablesEnabled = MenuOrderValidationModes.AllowsTableQr(mode)
            && await menuOrders.HasActiveTableAsync(placeId, cancellationToken);

        string? unavailableReason = null;
        if (settings is not { Enabled: true })
            unavailableReason = "disabled";
        else if (!await planGate.HasAsync(lot.OwnerId,
                     PlanFeature.MenuOrdering, cancellationToken))
            unavailableReason = "plan";
        else if (!await menuOrders.HasOrderableMenuItemAsync(
                     placeId, cancellationToken))
            unavailableReason = "noMenu";

        return new PublicMenuOrderingResponse(
            unavailableReason is null, mode, unavailableReason, tablesEnabled,
            settings?.PixMode ?? MenuOrderPixModes.Off);
    }

    /// <summary>
    /// Valida a presença do cliente logado (código, QR da mesa ou
    /// reserva confirmada valendo agora) e abre a sessão de 4 horas.
    /// </summary>
    public async Task<MenuOrderingValidationResponse> ValidateAsync(
        Guid userId, Guid placeId, ValidateMenuOrderingRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var lot = await GetPublicFoodLotAsync(placeId, cancellationToken);
        var settings = await RequireOrderingAvailableAsync(
            lot, cancellationToken);
        if (lot.OwnerId == userId)
            throw new ValidationException(
                "Você não precisa validar presença no seu próprio local.");
        if (attemptLimiter.IsBlocked(userId, placeId))
            throw new ValidationException(
                "Muitas tentativas de validação. Aguarde alguns minutos " +
                "e tente de novo, ou peça ajuda ao atendente.");

        var now = NowUtc();
        MenuOrderValidation validation;
        if (!string.IsNullOrWhiteSpace(request.TableToken))
        {
            if (!MenuOrderValidationModes.AllowsTableQr(settings.ValidationMode))
                throw Fail(userId, placeId,
                    "Este local valida a presença só pelo código. " +
                    "Peça o código ao atendente.");
            var table = await menuOrders.GetActiveTableByTokenHashAsync(
                placeId, HashToken(request.TableToken.Trim()),
                cancellationToken);
            if (table is null)
                throw Fail(userId, placeId,
                    "Este QR não vale mais para este local. " +
                    "Peça um QR atual ao atendente.");
            validation = MenuOrderValidation.Create(userId, placeId,
                MenuOrderValidation.MethodTableQr, table.Id, table.Name,
                table.TokenHash, now, now.Add(ValidationLifetime));
        }
        else if (!string.IsNullOrWhiteSpace(request.Code))
        {
            if (!MenuOrderValidationModes.AllowsCode(settings.ValidationMode))
                throw Fail(userId, placeId,
                    "Este local valida a presença só pelo QR da mesa. " +
                    "Aponte a câmera para o QR da sua mesa.");
            var code = NormalizeCode(request.Code);
            if (!settings.HasUsableCode(now)
                || !VerifyCode(placeId, code, settings.CodeHash!))
                throw Fail(userId, placeId,
                    "Código incorreto ou vencido. Confira o código " +
                    "exibido no local e tente de novo.");
            validation = MenuOrderValidation.Create(userId, placeId,
                MenuOrderValidation.MethodCode, tableId: null, tableName: null,
                settings.CodeHash, now, now.Add(ValidationLifetime));
        }
        else
        {
            // Sem código nem QR: reserva de mesa confirmada valendo
            // agora libera automaticamente.
            var reservation = await menuOrders
                .GetConfirmedReservationNowAsync(userId, placeId, now,
                    cancellationToken);
            if (reservation is null)
                throw new ValidationException(
                    "Informe o código do local ou leia o QR da mesa " +
                    "para validar que você está aqui. Quem tem reserva " +
                    "confirmada para agora é liberado automaticamente.");
            validation = MenuOrderValidation.Create(userId, placeId,
                MenuOrderValidation.MethodReservation, tableId: null,
                tableName: null, credentialHash: null, now,
                now.Add(ValidationLifetime));
        }

        menuOrders.AddValidation(validation);
        await menuOrders.SaveChangesAsync(cancellationToken);
        attemptLimiter.RegisterSuccess(userId, placeId);
        return new MenuOrderingValidationResponse(
            OwnerAccess.AsUtc(validation.ExpiresAtUtc)!.Value,
            validation.TableName);
    }

    /// <summary>
    /// Faz o pedido (logado, com validação vigente). Sem validação
    /// válida — ou com reserva confirmada valendo agora, que libera na
    /// hora — o pedido é recusado. Nasce "received", avisa o dono e
    /// registra a métrica menuOrder na mesma transação.
    /// </summary>
    public async Task<MenuOrderResponse> CreateOrderAsync(
        Guid userId, Guid placeId, CreateMenuOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var lot = await GetPublicFoodLotAsync(placeId, cancellationToken);
        await RequireOrderingAvailableAsync(lot, cancellationToken);
        if (lot.OwnerId == userId)
            throw new ValidationException(
                "Você não pode fazer pedido no seu próprio local.");
        var lines = ParseOrderLines(request);
        var paymentChoice = ParsePaymentChoice(request.PaymentChoice);

        var order = await menuOrders.InTransactionAsync(async () =>
        {
            // Lock do local: serializa pedidos/decisões e a conferência
            // de validação/anti-spam enxerga o estado atual.
            if (!await menuOrders.LockLotAsync(placeId, cancellationToken))
                throw new NotFoundException("Local não encontrado.");
            var freshLot = await parkingLots.GetByIdAsync(
                placeId, cancellationToken);
            if (freshLot is null || !freshLot.IsPubliclyVisible
                || !IsFoodType(freshLot.Type))
                throw new NotFoundException("Local não encontrado.");
            var settings = await RequireOrderingAvailableAsync(
                freshLot, cancellationToken);
            var now = NowUtc();

            var validation = await FindUsableValidationAsync(
                userId, placeId, settings, now, cancellationToken);
            if (validation is null)
            {
                // Reserva confirmada valendo agora libera na hora,
                // mesmo sem ter passado pelo validate.
                var reservation = await menuOrders
                    .GetConfirmedReservationNowAsync(userId, placeId, now,
                        cancellationToken);
                if (reservation is null)
                    throw new ValidationException(
                        "Valide que você está no local antes de pedir: " +
                        "informe o código do local ou leia o QR da mesa.");
                validation = MenuOrderValidation.Create(userId, placeId,
                    MenuOrderValidation.MethodReservation, tableId: null,
                    tableName: null, credentialHash: null, now,
                    now.Add(ValidationLifetime));
                menuOrders.AddValidation(validation);
            }

            // Anti-spam por conta+local, dentro do lock.
            if (await menuOrders.CountOpenOrdersAsync(
                    userId, placeId, cancellationToken)
                >= MaxOpenOrdersPerCustomer)
                throw new ValidationException(
                    "Você já tem pedidos em aberto neste local. " +
                    "Aguarde eles serem entregues para pedir de novo.");
            if (await menuOrders.CountOrdersSinceAsync(userId, placeId,
                    now.AddHours(-1), cancellationToken)
                >= MaxOrdersPerHourPerCustomer)
                throw new ValidationException(
                    "Muitos pedidos em pouco tempo neste local. " +
                    "Aguarde um pouco ou peça ao atendente.");

            // Forma de pagamento conforme o pixMode do local, conferida
            // dentro do lock (o dono pode ter mudado entre a tela e o
            // pedido — vale a configuração de agora).
            var payWithPix = ResolvePaymentChoice(settings, paymentChoice);

            // Itens com a linha travada, em ordem de id: a baixa de
            // estoque enxerga o saldo real e pedidos simultâneos
            // disputando as últimas unidades serializam aqui (além do
            // lock do local, que já ordena o todo).
            var menuItems = await menuOrders.LockMenuItemsAsync(placeId,
                lines.Select(l => l.MenuItemId).Distinct().ToList(),
                cancellationToken);
            var byId = menuItems.ToDictionary(i => i.Id);
            var optionGroups = await menuOrders.ListOptionGroupsAsync(
                byId.Keys.ToList(), cancellationToken);
            var groupsByItem = optionGroups
                .GroupBy(g => g.MenuItemId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var prepared = new List<PreparedLine>();
            foreach (var line in lines)
            {
                if (!byId.TryGetValue(line.MenuItemId, out var item))
                    throw new ValidationException(
                        "Um dos itens não está mais no cardápio deste " +
                        "local. Atualize a página e tente de novo.");
                if (item.IsSoldOut)
                    throw new ValidationException(
                        $"\"{item.Name}\" está esgotado no momento. " +
                        "Retire do pedido ou escolha outro item.");
                if (item.Price <= 0)
                    throw new ValidationException(
                        $"\"{item.Name}\" tem preço a consultar e não " +
                        "entra no pedido pelo aplicativo. Peça esse " +
                        "item ao atendente.");
                var chosen = ValidateChosenOptions(item,
                    groupsByItem.GetValueOrDefault(item.Id) ?? [],
                    line.OptionIds);
                var unitPrice = item.Price
                    + chosen.Sum(c => c.Option.PriceDelta);
                prepared.Add(new PreparedLine(line, item, unitPrice, chosen));
            }

            // Estoque finito: soma por item (o mesmo item pode vir em
            // linhas diferentes, com adicionais diferentes) e baixa
            // tudo ou nada — insuficiente nomeia o item e o saldo.
            foreach (var group in prepared.GroupBy(x => x.Item.Id))
            {
                var item = group.First().Item;
                var needed = group.Sum(x => x.Line.Quantity);
                if (item.StockQuantity is { } stock && needed > stock)
                    throw new ValidationException(
                        $"\"{item.Name}\" só tem {stock} unidade(s) " +
                        "disponível(is) no momento. Ajuste a quantidade " +
                        "ou escolha outro item.");
            }
            foreach (var group in prepared.GroupBy(x => x.Item.Id))
                group.First().Item.DecreaseStock(
                    group.Sum(x => x.Line.Quantity), now);

            var total = prepared.Sum(x => x.UnitPrice * x.Line.Quantity);
            var created = MenuOrder.Create(placeId, freshLot.Name, userId,
                validation.TableId, validation.TableName,
                request.Note, total, now);
            if (payWithPix)
                // Snapshot do Pix: trocar a chave do local depois não
                // muda o copia-e-cola deste pedido.
                created.SetPixPayment(settings.PixKey!,
                    settings.PixReceiverName!, settings.PixReceiverCity!,
                    total, NewPixTxId(created.Id), now);
            menuOrders.AddOrder(created);
            // Via DbSet, não só pela navegação (lição dos horários); as
            // MESMAS instâncias vão para a coleção, para o DTO sair sem
            // nova ida ao banco e sem duplicar na gravação seguinte.
            var createdItems = new List<MenuOrderItem>();
            var createdOptions = new List<MenuOrderItemOption>();
            foreach (var x in prepared)
            {
                var createdItem = MenuOrderItem.Create(created.Id, x.Item.Id,
                    x.Item.Name, x.UnitPrice, x.Line.Quantity, x.Line.Note);
                // Só devolve depois quem baixou de verdade (estoque
                // finito no ato do pedido).
                if (x.Item.StockQuantity is not null)
                    createdItem.MarkStockDecremented();
                foreach (var (group, option) in x.Chosen)
                {
                    var snapshot = MenuOrderItemOption.Create(
                        createdItem.Id, option.Id, group.Name, option.Name,
                        option.PriceDelta);
                    createdOptions.Add(snapshot);
                    createdItem.Options.Add(snapshot);
                }
                createdItems.Add(createdItem);
                created.Items.Add(createdItem);
            }
            menuOrders.AddOrderItems(createdItems);
            menuOrders.AddOrderItemOptions(createdOptions);
            await events.AddRangeAsync(
                [ParkingLotEvent.Create(placeId,
                    ParkingLotEventType.MenuOrder, now)],
                cancellationToken);
            await menuOrders.SaveChangesAsync(cancellationToken);
            return (Created: created, FreshLot: freshLot);
        }, cancellationToken);

        await notificationService.NotifyMenuOrderCreatedAsync(
            order.Created, order.FreshLot, user.Name, cancellationToken);
        await PushOrderChangedAsync(order.Created, order.FreshLot.OwnerId,
            cancellationToken);
        return ToResponse(order.Created, customerName: null);
    }

    private record PreparedLine(CreateLine Line, MenuItem Item,
        decimal UnitPrice,
        IReadOnlyList<(MenuItemOptionGroup Group, MenuItemOption Option)> Chosen);

    /// <summary>
    /// Confere os adicionais escolhidos numa linha: toda opção existe
    /// num grupo DESTE item e está disponível, e cada grupo respeita
    /// obrigatório/mínimo/máximo. Item sem grupo e sem escolha passa
    /// como sempre foi.
    /// </summary>
    private static IReadOnlyList<(MenuItemOptionGroup Group,
        MenuItemOption Option)> ValidateChosenOptions(MenuItem item,
            IReadOnlyList<MenuItemOptionGroup> groups,
            IReadOnlyList<Guid> optionIds)
    {
        var chosen = new List<(MenuItemOptionGroup Group,
            MenuItemOption Option)>();
        var byOptionId = groups
            .SelectMany(g => g.Options.Select(o => (Group: g, Option: o)))
            .ToDictionary(x => x.Option.Id);
        foreach (var optionId in optionIds)
        {
            if (!byOptionId.TryGetValue(optionId, out var found))
                throw new ValidationException(
                    $"Um dos adicionais escolhidos não pertence a " +
                    $"\"{item.Name}\". Atualize a página e tente de novo.");
            if (!found.Option.IsAvailable)
                throw new ValidationException(
                    $"O adicional \"{found.Option.Name}\" de " +
                    $"\"{item.Name}\" está esgotado no momento. " +
                    "Escolha outro ou retire do pedido.");
            chosen.Add(found);
        }
        foreach (var group in groups.OrderBy(g => g.SortOrder))
        {
            var count = chosen.Count(c => c.Item1.Id == group.Id);
            if (count < group.EffectiveMinSelections)
                throw new ValidationException(
                    group.EffectiveMinSelections == 1
                        ? $"Escolha uma opção de \"{group.Name}\" para " +
                          $"\"{item.Name}\"."
                        : $"Escolha pelo menos {group.EffectiveMinSelections} " +
                          $"opções de \"{group.Name}\" para \"{item.Name}\".");
            if (count > group.MaxSelections)
                throw new ValidationException(
                    group.MaxSelections == 1
                        ? $"Escolha só uma opção de \"{group.Name}\" para " +
                          $"\"{item.Name}\"."
                        : $"Escolha no máximo {group.MaxSelections} opções " +
                          $"de \"{group.Name}\" para \"{item.Name}\".");
        }
        return chosen;
    }

    private static string? ParsePaymentChoice(string? paymentChoice)
    {
        if (string.IsNullOrWhiteSpace(paymentChoice))
            return null;
        var trimmed = paymentChoice.Trim();
        var match = MenuOrderPaymentMethods.All.FirstOrDefault(
            m => string.Equals(m, trimmed, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ValidationException(
            "Informe a forma de pagamento (paymentChoice): pix ou payAtPlace.");
    }

    /// <summary>
    /// Decide Pix ou pagar no local pelo pixMode: off só aceita no
    /// local (pedir Pix é 400, não silêncio), required exige Pix
    /// explícito, optional aceita a escolha (omitido = no local).
    /// </summary>
    private static bool ResolvePaymentChoice(MenuOrderSettings settings,
        string? paymentChoice) => settings.PixMode switch
    {
        MenuOrderPixModes.Required => paymentChoice
                == MenuOrderPaymentMethods.Pix
            ? true
            : throw new ValidationException(
                "Este local só aceita pagamento por Pix nos pedidos " +
                "pelo aplicativo. Escolha pagar com Pix para continuar."),
        MenuOrderPixModes.Optional =>
            paymentChoice == MenuOrderPaymentMethods.Pix,
        _ => paymentChoice == MenuOrderPaymentMethods.Pix
            ? throw new ValidationException(
                "Este local não aceita Pix pelo aplicativo no " +
                "momento. O acerto é no local, com o atendente.")
            : false,
    };

    /// <summary>
    /// Txid do Pix: "M" + 24 hex do id do pedido/parte (25 caracteres
    /// alfanuméricos, único e rastreável até o pedido). Guardado no
    /// snapshot; o payload nasce dele.
    /// </summary>
    private static string NewPixTxId(Guid id) =>
        $"M{id:N}"[..25];

    /// <summary>Pedidos da conta (recentes primeiro, teto de 100).</summary>
    public async Task<MenuOrderListResponse> ListMineAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        var rows = await menuOrders.ListOrdersByUserAsync(
            userId, MaxMineListed, cancellationToken);
        return new MenuOrderListResponse(
            rows.Select(o => ToResponse(o, customerName: null)).ToList());
    }

    /// <summary>
    /// Cliente cancela o próprio pedido, só antes do aceite. Pedido de
    /// outra conta ou inexistente é 404; já aceito é 400.
    /// </summary>
    public async Task<MenuOrderResponse> CancelMineAsync(Guid userId,
        Guid orderId, CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var order = await menuOrders.GetOrderAsync(orderId, cancellationToken);
        if (order is null || order.UserId != userId)
            throw new NotFoundException("Pedido não encontrado.");
        var lot = order.ParkingLot!;
        await menuOrders.InTransactionAsync(async () =>
        {
            await menuOrders.LockLotAsync(order.ParkingLotId, cancellationToken);
            await menuOrders.ReloadOrderAsync(order, cancellationToken);
            var now = NowUtc();
            order.CancelByCustomer(now);
            await ReturnStockAsync(order, now, cancellationToken);
            await menuOrders.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);

        await notificationService.NotifyMenuOrderCancelledByCustomerAsync(
            order, lot, user.Name, cancellationToken);
        await PushOrderChangedAsync(order, lot.OwnerId, cancellationToken);
        return ToResponse(order, customerName: null);
    }

    // ----- pagamento (Pix manual) e divisão -----

    /// <summary>
    /// Cliente avisa que pagou o Pix do pedido inteiro
    /// (POST /me/menu-orders/{id}/payment/claim-paid): unpaid →
    /// awaitingConfirmation, dono é avisado para conferir no banco
    /// dele. Pedido de outra conta: 404; sem Pix, dividido ou já
    /// avisado/pago: 400.
    /// </summary>
    public async Task<MenuOrderResponse> ClaimPixPaidAsync(Guid userId,
        Guid orderId, CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var order = await GetMineOrderAsync(userId, orderId, cancellationToken);
        var lot = order.ParkingLot!;
        await menuOrders.InTransactionAsync(async () =>
        {
            await menuOrders.LockLotAsync(order.ParkingLotId, cancellationToken);
            await menuOrders.ReloadOrderAsync(order, cancellationToken);
            order.ClaimPixPaid(NowUtc());
            await menuOrders.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);
        await notificationService.NotifyMenuOrderPaymentClaimedAsync(
            order, lot, user.Name, cancellationToken);
        await PushOrderChangedAsync(order, lot.OwnerId, cancellationToken);
        return ToResponse(order, customerName: null);
    }

    /// <summary>
    /// Dono confirma o recebimento do pedido inteiro
    /// (POST /parking-lots/{id}/menu-orders/{orderId}/payment/confirm):
    /// unpaid/awaitingConfirmation → paid. Vale para Pix (conferiu no
    /// banco) e para pagar no local (recebeu no balcão). Outro dono ou
    /// pedido de outro local: 404. Sem trava de plano: fechar
    /// pagamento de pedido existente é grandfather, como concluir.
    /// </summary>
    public async Task<MenuOrderResponse> ConfirmPaymentAsync(Guid ownerId,
        Guid placeId, Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var order = await GetOwnedOrderAsync(placeId, orderId, cancellationToken);
        await menuOrders.InTransactionAsync(async () =>
        {
            await menuOrders.LockLotAsync(placeId, cancellationToken);
            await menuOrders.ReloadOrderAsync(order, cancellationToken);
            order.ConfirmPayment(NowUtc());
            await menuOrders.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);
        await notificationService.NotifyMenuOrderPaymentConfirmedAsync(
            order, lot, cancellationToken);
        await PushOrderChangedAsync(order, lot.OwnerId, cancellationToken);
        return ToResponse(order, order.User?.Name, order.User?.AvatarUrl);
    }

    /// <summary>
    /// Dono marca o estorno manual feito por fora
    /// (POST .../payment/refund-manual): paid/awaitingConfirmation →
    /// refundedManual, encerrando o refundPending de pedido cancelado/
    /// recusado. O sistema não move dinheiro nenhum: quem estorna é o
    /// dono, no banco dele.
    /// </summary>
    public async Task<MenuOrderResponse> RefundManualAsync(Guid ownerId,
        Guid placeId, Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var order = await GetOwnedOrderAsync(placeId, orderId, cancellationToken);
        await menuOrders.InTransactionAsync(async () =>
        {
            await menuOrders.LockLotAsync(placeId, cancellationToken);
            await menuOrders.ReloadOrderAsync(order, cancellationToken);
            order.MarkRefundedManual(NowUtc());
            await menuOrders.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);
        await notificationService.NotifyMenuOrderPaymentRefundedAsync(
            order, lot, cancellationToken);
        await PushOrderChangedAsync(order, lot.OwnerId, cancellationToken);
        return ToResponse(order, order.User?.Name, order.User?.AvatarUrl);
    }

    /// <summary>
    /// Divide a conta do próprio pedido em 2–20 partes
    /// (POST /me/menu-orders/{id}/split): centavos exatos somando o
    /// total (resto nos primeiros), Pix próprio por parte quando
    /// configurado. Recriar substitui partes não pagas; parte avisada/
    /// paga, pedido cancelado/recusado ou já pago/estornado por
    /// inteiro: 400. Não exige o pedido ser Pix.
    /// </summary>
    public async Task<MenuOrderResponse> SplitOrderAsync(Guid userId,
        Guid orderId, SplitMenuOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        if (request.People is not { } people
            || people is < MenuOrder.MinSplitPeople
                or > MenuOrder.MaxSplitPeople)
            throw new ValidationException(
                $"Informe em quantas pessoas dividir (people): de " +
                $"{MenuOrder.MinSplitPeople} a {MenuOrder.MaxSplitPeople}.");
        var order = await GetMineOrderAsync(userId, orderId, cancellationToken);
        var lot = order.ParkingLot!;
        await menuOrders.InTransactionAsync(async () =>
        {
            await menuOrders.LockLotAsync(order.ParkingLotId, cancellationToken);
            await menuOrders.ReloadOrderAsync(order, cancellationToken);
            var now = NowUtc();
            if (order.Status is MenuOrder.StatusCancelled
                or MenuOrder.StatusRejected)
                throw new ValidationException(
                    "Pedido cancelado ou recusado não divide a conta.");
            if (order.PaymentStatus
                == MenuOrderPaymentStatuses.RefundedManual)
                throw new ValidationException(
                    "O pagamento deste pedido já foi estornado e não " +
                    "dá para dividir.");
            if (order.SplitParts.Any(part => part.PaymentStatus
                    != MenuOrderPaymentStatuses.Unpaid))
                throw new ValidationException(
                    "Parte da divisão já foi avisada ou paga: não dá " +
                    "para refazer a divisão. Fale com o atendente.");
            if (order.SplitParts.Count == 0
                && order.PaymentStatus != MenuOrderPaymentStatuses.Unpaid)
                throw new ValidationException(
                    order.PaymentStatus == MenuOrderPaymentStatuses.Paid
                        ? "Este pedido já está pago por inteiro e não " +
                          "precisa dividir."
                        : "O pagamento deste pedido já foi avisado ou " +
                          "encerrado e não dá para dividir agora.");

            // Pix das partes: snapshot do pedido quando ele é Pix;
            // senão, a configuração atual do local se o Pix estiver
            // ligado (dividir não exige o pedido ser Pix); sem Pix
            // configurado, parte é só cálculo.
            string? pixKey = order.PixKey;
            string? pixName = order.PixReceiverName;
            string? pixCity = order.PixReceiverCity;
            if (pixKey is null)
            {
                var settings = await menuOrders.GetSettingsAsync(
                    order.ParkingLotId, cancellationToken);
                if (settings is { HasUsablePix: true })
                {
                    pixKey = settings.PixKey;
                    pixName = settings.PixReceiverName;
                    pixCity = settings.PixReceiverCity;
                }
            }

            var totalCents = (long)decimal.Round(order.Total * 100m);
            var baseCents = totalCents / people;
            var remainder = (int)(totalCents % people);
            if (baseCents <= 0)
                throw new ValidationException(
                    "O total deste pedido é pequeno demais para " +
                    $"dividir em {people} pessoas.");

            // Substitui as partes antigas (todas não pagas, conferido
            // acima) pelas novas, na mesma transação. Apaga e grava
            // antes de inserir: o índice único (pedido, parte) não
            // aceita a parte nova 1 enquanto a antiga 1 existe.
            var oldParts = order.SplitParts.ToList();
            if (oldParts.Count > 0)
            {
                menuOrders.RemoveSplitParts(oldParts);
                order.SplitParts.Clear();
                await menuOrders.SaveChangesAsync(cancellationToken);
            }
            var newParts = new List<MenuOrderSplitPart>();
            for (var index = 1; index <= people; index++)
            {
                var cents = baseCents + (index <= remainder ? 1 : 0);
                var part = MenuOrderSplitPart.Create(order.Id, index,
                    cents / 100m, now);
                if (pixKey is not null)
                    part.SetPix(pixKey, pixName!, pixCity!,
                        NewPixTxId(part.Id), now);
                newParts.Add(part);
                order.SplitParts.Add(part);
            }
            menuOrders.AddSplitParts(newParts);
            order.SetSplitPeople(people, now);
            order.RefreshPaymentStatusFromSplit(now);
            await menuOrders.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);
        await PushOrderChangedAsync(order, lot.OwnerId, cancellationToken);
        return ToResponse(order, customerName: null);
    }

    /// <summary>
    /// Cliente avisa que pagou o Pix de uma parte
    /// (POST /me/menu-orders/{id}/split/{partId}/claim-paid).
    /// </summary>
    public async Task<MenuOrderResponse> ClaimSplitPartPaidAsync(
        Guid userId, Guid orderId, Guid partId,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var order = await GetMineOrderAsync(userId, orderId, cancellationToken);
        var lot = order.ParkingLot!;
        MenuOrderSplitPart? claimed = null;
        await menuOrders.InTransactionAsync(async () =>
        {
            await menuOrders.LockLotAsync(order.ParkingLotId, cancellationToken);
            await menuOrders.ReloadOrderAsync(order, cancellationToken);
            if (order.Status is MenuOrder.StatusCancelled
                or MenuOrder.StatusRejected)
                throw new ValidationException(
                    "Este pedido foi encerrado e não aceita aviso de " +
                    "pagamento.");
            if (order.PaymentStatus
                == MenuOrderPaymentStatuses.RefundedManual)
                throw new ValidationException(
                    "O pagamento deste pedido já foi estornado.");
            claimed = FindSplitPart(order, partId);
            var now = NowUtc();
            claimed.ClaimPixPaid(now);
            order.RefreshPaymentStatusFromSplit(now);
            await menuOrders.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);
        await notificationService.NotifyMenuOrderSplitPaymentClaimedAsync(
            order, lot, claimed!, user.Name, cancellationToken);
        await PushOrderChangedAsync(order, lot.OwnerId, cancellationToken);
        return ToResponse(order, customerName: null);
    }

    /// <summary>
    /// Dono confirma o recebimento de uma parte
    /// (POST /parking-lots/{id}/menu-orders/{orderId}/split/{partId}/confirm).
    /// </summary>
    public async Task<MenuOrderResponse> ConfirmSplitPartAsync(Guid ownerId,
        Guid placeId, Guid orderId, Guid partId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedFoodLotAsync(ownerId, placeId, cancellationToken);
        var order = await GetOwnedOrderAsync(placeId, orderId, cancellationToken);
        MenuOrderSplitPart? confirmed = null;
        await menuOrders.InTransactionAsync(async () =>
        {
            await menuOrders.LockLotAsync(placeId, cancellationToken);
            await menuOrders.ReloadOrderAsync(order, cancellationToken);
            if (order.Status is MenuOrder.StatusCancelled
                or MenuOrder.StatusRejected)
                throw new ValidationException(
                    "Pedido cancelado/recusado não se confirma como " +
                    "pago: se o dinheiro entrou, marque o estorno manual.");
            if (order.PaymentStatus
                == MenuOrderPaymentStatuses.RefundedManual)
                throw new ValidationException(
                    "O pagamento deste pedido já foi estornado.");
            confirmed = FindSplitPart(order, partId);
            var now = NowUtc();
            confirmed.ConfirmPayment(now);
            order.RefreshPaymentStatusFromSplit(now);
            await menuOrders.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);
        await notificationService.NotifyMenuOrderSplitPaymentConfirmedAsync(
            order, lot, confirmed!, cancellationToken);
        await PushOrderChangedAsync(order, lot.OwnerId, cancellationToken);
        return ToResponse(order, order.User?.Name, order.User?.AvatarUrl);
    }

    private async Task<MenuOrder> GetMineOrderAsync(Guid userId, Guid orderId,
        CancellationToken cancellationToken)
    {
        var order = await menuOrders.GetOrderAsync(orderId, cancellationToken);
        if (order is null || order.UserId != userId)
            throw new NotFoundException("Pedido não encontrado.");
        return order;
    }

    private async Task<MenuOrder> GetOwnedOrderAsync(Guid placeId,
        Guid orderId, CancellationToken cancellationToken)
    {
        var order = await menuOrders.GetOrderAsync(orderId, cancellationToken);
        if (order is null || order.ParkingLotId != placeId)
            throw new NotFoundException("Pedido não encontrado.");
        return order;
    }

    private static MenuOrderSplitPart FindSplitPart(MenuOrder order,
        Guid partId) =>
        order.SplitParts.FirstOrDefault(part => part.Id == partId)
        ?? throw new NotFoundException("Parte da divisão não encontrada.");

    /// <summary>
    /// Devolve o estoque finito do pedido (cancelar/recusar), uma
    /// única vez: a flag StockSettled no pedido é a trava, e as linhas
    /// dos itens são travadas em ordem de id (mesma ordem da baixa).
    /// Item excluído do cardápio depois do pedido simplesmente não
    /// recebe devolução; item que voltou a ilimitado continua
    /// ilimitado. Exige transação + lock do local já pegos. Não salva:
    /// quem chama grava junto com a decisão.
    /// </summary>
    private async Task ReturnStockAsync(MenuOrder order, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (order.StockSettled)
            return;
        order.MarkStockSettled();
        var quantities = order.Items
            .Where(i => i.StockDecremented)
            .GroupBy(i => i.MenuItemId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        if (quantities.Count == 0)
            return;
        var items = await menuOrders.LockMenuItemsAsync(
            order.ParkingLotId, quantities.Keys.ToList(), cancellationToken);
        foreach (var item in items)
            item.IncreaseStock(quantities[item.Id], nowUtc);
    }

    // ----- internos -----

    /// <summary>
    /// Sessão de validação ainda boa de verdade: não expirada, método
    /// permitido pelo modo atual e código/token ainda sendo o atual
    /// (código trocado/expirado, QR girado, mesa desativada/excluída
    /// derrubam). Devolve a mais recente que passar.
    /// </summary>
    private async Task<MenuOrderValidation?> FindUsableValidationAsync(
        Guid userId, Guid placeId, MenuOrderSettings settings, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var sessions = await menuOrders.ListValidationsAsync(
            userId, placeId, nowUtc, cancellationToken);
        foreach (var session in sessions)
        {
            switch (session.Method)
            {
                case MenuOrderValidation.MethodReservation:
                    return session;
                case MenuOrderValidation.MethodCode:
                    if (MenuOrderValidationModes.AllowsCode(settings.ValidationMode)
                        && settings.HasUsableCode(nowUtc)
                        && session.CredentialHash == settings.CodeHash)
                        return session;
                    break;
                case MenuOrderValidation.MethodTableQr:
                    if (!MenuOrderValidationModes.AllowsTableQr(
                            settings.ValidationMode)
                        || session.TableId is not { } tableId)
                        break;
                    var table = await menuOrders.GetTableAsync(
                        tableId, cancellationToken);
                    if (table is { IsActive: true }
                        && table.ParkingLotId == placeId
                        && table.TokenHash == session.CredentialHash)
                        return session;
                    break;
            }
        }
        return null;
    }

    /// <summary>
    /// Comanda aceitando pedido agora? Ligada + dono Pro/Multi; senão
    /// 400 em português sem expor o plano do dono ao cliente.
    /// </summary>
    private async Task<MenuOrderSettings> RequireOrderingAvailableAsync(
        ParkingLot lot, CancellationToken cancellationToken)
    {
        var settings = await menuOrders.GetSettingsAsync(
            lot.Id, cancellationToken);
        if (settings is not { Enabled: true })
            throw new ValidationException(
                "Este local não está aceitando pedidos pelo cardápio " +
                "no momento.");
        if (!await planGate.HasAsync(lot.OwnerId, PlanFeature.MenuOrdering,
                cancellationToken))
            throw new ValidationException(
                "Este local não está aceitando pedidos pelo cardápio " +
                "no momento.");
        return settings;
    }

    private record CreateLine(Guid MenuItemId, int Quantity, string? Note,
        IReadOnlyList<Guid> OptionIds);

    private static IReadOnlyList<CreateLine> ParseOrderLines(
        CreateMenuOrderRequest request)
    {
        if (request.Items is null || request.Items.Count == 0)
            throw new ValidationException(
                "Escolha ao menos um item do cardápio para pedir.");
        if (request.Note is { Length: > MenuOrder.MaxNoteLength })
            throw new ValidationException(
                $"A observação do pedido deve ter no máximo " +
                $"{MenuOrder.MaxNoteLength} caracteres.");
        var lines = new List<CreateLine>();
        foreach (var item in request.Items)
        {
            if (item.MenuItemId is not { } menuItemId
                || menuItemId == Guid.Empty)
                throw new ValidationException(
                    "Um dos itens do pedido está sem identificação. " +
                    "Atualize a página e tente de novo.");
            if (item.Quantity is not { } quantity
                || quantity is < MenuOrderItem.MinQuantity
                    or > MenuOrderItem.MaxQuantity)
                throw new ValidationException(
                    $"A quantidade de cada item deve ser de " +
                    $"{MenuOrderItem.MinQuantity} a " +
                    $"{MenuOrderItem.MaxQuantity}.");
            var note = string.IsNullOrWhiteSpace(item.Note)
                ? null
                : item.Note.Trim();
            if (note is { Length: > MenuOrderItem.MaxNoteLength })
                throw new ValidationException(
                    $"A observação do item deve ter no máximo " +
                    $"{MenuOrderItem.MaxNoteLength} caracteres.");
            var optionIds = ParseOptionIds(item.OptionIds);
            // Mesmo item + mesma observação + mesmos adicionais
            // repetidos viram uma linha só (adicional diferente é
            // linha diferente: o preço unitário muda).
            var existing = lines.FindIndex(l =>
                l.MenuItemId == menuItemId && l.Note == note
                && l.OptionIds.Count == optionIds.Count
                && l.OptionIds.All(optionIds.Contains));
            if (existing >= 0)
            {
                var merged = lines[existing].Quantity + quantity;
                if (merged > MenuOrderItem.MaxQuantity)
                    throw new ValidationException(
                        $"A quantidade de cada item deve ser de " +
                        $"{MenuOrderItem.MinQuantity} a " +
                        $"{MenuOrderItem.MaxQuantity}.");
                lines[existing] = lines[existing] with { Quantity = merged };
            }
            else
            {
                lines.Add(new CreateLine(menuItemId, quantity, note, optionIds));
            }
        }
        if (lines.Count > MaxOrderLines)
            throw new ValidationException(
                $"Um pedido pode ter no máximo {MaxOrderLines} itens " +
                "diferentes. Divida em dois pedidos ou peça ao atendente.");
        if (lines.Sum(l => l.Quantity) > MaxOrderTotalQuantity)
            throw new ValidationException(
                $"Um pedido pode ter no máximo {MaxOrderTotalQuantity} " +
                "itens no total. Divida em dois pedidos ou peça ao atendente.");
        return lines;
    }

    /// <summary>Teto de adicionais por linha (grupos × opções reais é bem menos).</summary>
    public const int MaxOptionsPerLine = 50;

    private static IReadOnlyList<Guid> ParseOptionIds(
        IReadOnlyList<Guid>? optionIds)
    {
        if (optionIds is null || optionIds.Count == 0)
            return [];
        if (optionIds.Count > MaxOptionsPerLine)
            throw new ValidationException(
                "Adicionais demais num item só. Atualize a página e " +
                "tente de novo.");
        if (optionIds.Any(id => id == Guid.Empty))
            throw new ValidationException(
                "Um dos adicionais do pedido está sem identificação. " +
                "Atualize a página e tente de novo.");
        if (optionIds.Distinct().Count() != optionIds.Count)
            throw new ValidationException(
                "O mesmo adicional foi escolhido mais de uma vez no " +
                "mesmo item. Confira o pedido e tente de novo.");
        return optionIds;
    }

    private ValidationException Fail(Guid userId, Guid placeId, string message)
    {
        attemptLimiter.RegisterFailure(userId, placeId);
        return new ValidationException(message);
    }

    private async Task<ParkingLot> GetOwnedFoodLotAsync(Guid ownerId,
        Guid placeId, CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetByIdAsync(placeId, cancellationToken);
        // 404 também quando é de outro dono: não confirma a existência.
        if (lot is null || !lot.IsActive || lot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");
        if (!IsFoodType(lot.Type))
            throw new ValidationException(
                "Pedidos pelo cardápio só existem em quiosque, bar, " +
                "pizzaria, café, sorveteria e padaria.");
        return lot;
    }

    private async Task<MenuOrderTable> GetOwnedTableAsync(Guid placeId,
        Guid tableId, CancellationToken cancellationToken)
    {
        var table = await menuOrders.GetTableAsync(tableId, cancellationToken);
        if (table is null || table.ParkingLotId != placeId)
            throw new NotFoundException("Mesa não encontrada.");
        return table;
    }

    private async Task<ParkingLot> GetPublicFoodLotAsync(Guid placeId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetActiveByIdAsync(
            placeId, cancellationToken);
        if (lot is null || !IsFoodType(lot.Type))
            throw new NotFoundException("Local não encontrado.");
        return lot;
    }

    private async Task<User> GetUserOrThrowAsync(Guid userId,
        CancellationToken cancellationToken) =>
        await users.GetByIdAsync(userId, cancellationToken)
        ?? throw new InvalidCredentialsException(
            "Sua sessão não é mais válida. Entre novamente.");

    private async Task PushOrderChangedAsync(MenuOrder order, Guid? ownerId,
        CancellationToken cancellationToken)
    {
        var payload = new MenuOrderChangedPayload(
            order.Id, order.ParkingLotId, order.Status);
        await realtime.NotifyMenuOrderChangedAsync(
            order.UserId, payload, cancellationToken);
        if (ownerId is { } owner && owner != order.UserId)
            await realtime.NotifyMenuOrderChangedAsync(
                owner, payload, cancellationToken);
    }

    // ----- código e token -----

    private static string GenerateCode() => string.Create(CodeLength, 0,
        static (span, _) =>
        {
            for (var i = 0; i < span.Length; i++)
                span[i] = CodeAlphabet[
                    RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        });

    /// <summary>Normaliza o código digitado: caixa, espaços e hífen não importam.</summary>
    private static string NormalizeCode(string code) =>
        new(code.Trim().ToUpperInvariant()
            .Where(c => c is not (' ' or '-')).ToArray());

    /// <summary>
    /// Hash do código curto: PBKDF2-SHA256 com o id do local como sal —
    /// código de 6 caracteres com hash rápido cairia em força bruta
    /// offline se o banco vazasse; o custo por conferência é pequeno e
    /// o freio de tentativas limita o abuso online.
    /// </summary>
    /// <summary>Público só para o seed demo gravar o código de demonstração com o mesmo hash.</summary>
    public static string HashCode(Guid placeId, string code)
    {
        var salt = Encoding.UTF8.GetBytes($"mare-menu-order-code:{placeId}");
        var hash = Rfc2898DeriveBytes.Pbkdf2(code, salt, CodeHashIterations,
            HashAlgorithmName.SHA256, 32);
        return $"pbkdf2${CodeHashIterations}${Convert.ToBase64String(hash)}";
    }

    private static bool VerifyCode(Guid placeId, string code, string storedHash)
    {
        var candidate = HashCode(placeId, code);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(candidate),
            Encoding.UTF8.GetBytes(storedHash));
    }

    private static string GenerateTableToken() =>
        Base64Url.Encode(RandomNumberGenerator.GetBytes(32));

    /// <summary>Hash SHA-256 (hex) do token da mesa — token longo dispensa PBKDF2.</summary>
    /// <summary>Público só para o seed demo gravar o token de demonstração com o mesmo hash.</summary>
    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))
            .ToLowerInvariant();

    // ----- filtros e DTOs -----

    private static string ParseValidationMode(string? mode)
    {
        var trimmed = mode?.Trim();
        var match = MenuOrderValidationModes.All.FirstOrDefault(
            m => string.Equals(m, trimmed, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ValidationException(
            "Informe o modo de validação (validationMode): code, " +
            "tableQr ou both.");
    }

    private static string? ParseStatusFilter(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
            return null;
        var trimmed = status.Trim();
        var match = MenuOrder.AllStatuses.FirstOrDefault(
            s => string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ValidationException(
            "Status inválido. Use received, accepted, ready, delivered, " +
            "rejected ou cancelled.");
    }

    private static (DateTime FromUtc, DateTime ToUtc)? ParseDateFilter(
        string? date)
    {
        if (string.IsNullOrWhiteSpace(date))
            return null;
        if (!DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            throw new ValidationException(
                "Data inválida (date): use o formato YYYY-MM-DD.");
        return DayRangeUtc(day);
    }

    private (DateTime FromUtc, DateTime ToUtc) TodayRangeUtc()
    {
        var todaySp = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(),
                SaoPauloTimeZone).DateTime);
        return DayRangeUtc(todaySp);
    }

    private static (DateTime FromUtc, DateTime ToUtc) DayRangeUtc(DateOnly daySp)
    {
        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(
            daySp.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified),
            SaoPauloTimeZone);
        var toUtc = TimeZoneInfo.ConvertTimeToUtc(
            daySp.AddDays(1).ToDateTime(TimeOnly.MinValue,
                DateTimeKind.Unspecified),
            SaoPauloTimeZone);
        return (fromUtc, toUtc);
    }

    private static IReadOnlyList<MenuOrder> OrderQueueFirst(
        IReadOnlyList<MenuOrder> rows)
    {
        var open = rows
            .Where(o => MenuOrder.OpenStatuses.Contains(o.Status))
            .OrderBy(o => o.CreatedAtUtc).ThenBy(o => o.Id);
        var finished = rows
            .Where(o => !MenuOrder.OpenStatuses.Contains(o.Status))
            .OrderByDescending(o => o.CreatedAtUtc).ThenByDescending(o => o.Id);
        return open.Concat(finished).ToList();
    }

    private static MenuOrderSettingsResponse ToSettingsResponse(
        MenuOrderSettings? settings) => new(
        settings?.Enabled ?? false,
        settings?.ValidationMode ?? MenuOrderValidationModes.Both,
        settings?.CodeValidHours,
        settings?.CodeHash is not null,
        OwnerAccess.AsUtc(settings?.CodeExpiresAtUtc),
        settings?.PixMode ?? MenuOrderPixModes.Off,
        settings?.PixKey is not null,
        // A chave inteira nunca volta: só a máscara.
        settings?.PixKey is { } pixKey ? PixKey.Mask(pixKey) : null,
        settings?.PixReceiverName,
        settings?.PixReceiverCity);

    private static MenuOrderTableResponse ToTableResponse(MenuOrderTable table) =>
        new(table.Id, table.Name, table.IsActive, HasToken: true,
            OwnerAccess.AsUtc(table.CreatedAtUtc)!.Value,
            OwnerAccess.AsUtc(table.UpdatedAtUtc)!.Value);

    private static MenuOrderTableTokenResponse ToTableTokenResponse(
        Guid placeId, MenuOrderTable table, string token) => new(
        ToTableResponse(table), token, $"/local/{placeId}?mesa={token}");

    internal static MenuOrderResponse ToResponse(MenuOrder order,
        string? customerName, string? customerAvatarUrl = null) => new(
        order.Id,
        order.ParkingLotId,
        order.PlaceName,
        order.TableName,
        order.Status,
        order.Items
            .Select(i => new MenuOrderItemResponse(i.MenuItemId, i.Name,
                i.UnitPrice, i.Quantity, i.Note, i.LineTotal,
                i.Options
                    .Select(o => new MenuOrderItemOptionResponse(
                        o.MenuItemOptionId, o.GroupName, o.OptionName,
                        o.PriceDelta))
                    .ToList()))
            .ToList(),
        order.Total,
        order.Note,
        order.StatusReason,
        OwnerAccess.AsUtc(order.CreatedAtUtc)!.Value,
        OwnerAccess.AsUtc(order.UpdatedAtUtc)!.Value,
        customerName,
        order.PaymentStatus,
        order.PaymentMethod,
        // Copia-e-cola gerado do snapshot congelado no pedido.
        order.PixKey is not null && order.PixTxId is not null
            && order.PixAmount is { } pixAmount
            ? PixPayload.Build(order.PixKey, pixAmount,
                order.PixReceiverName!, order.PixReceiverCity!,
                order.PixTxId)
            : null,
        order.PixTxId,
        order.SplitPeople,
        order.SplitParts
            .OrderBy(part => part.Index)
            .Select(part => new MenuOrderSplitPartResponse(
                part.Id, part.Index, part.Amount, part.PaymentStatus,
                part.HasPix
                    ? PixPayload.Build(part.PixKey!, part.Amount,
                        part.PixReceiverName!, part.PixReceiverCity!,
                        part.PixTxId!)
                    : null,
                part.PixTxId))
            .ToList(),
        order.RefundPending,
        customerAvatarUrl);

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
