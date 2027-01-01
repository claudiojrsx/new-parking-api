namespace Parking.Application.Dtos;

/// <summary>
/// Comanda digital (pedido pelo cardápio com validação no local), com
/// adicionais por item, estoque finito opcional, Pix MANUAL sem PSP
/// (copia-e-cola do dono, confirmação manual) e divisão da conta.
/// Tipos com comida: beachKiosk, bar, pizzeria, cafe,
/// iceCreamShop, bakery e steakhouse (perfumery não tem comanda). Recurso Pro/Multi do dono
/// (planFeatures.menuOrdering): ligar/configurar/aceitar exige Pro;
/// desligar, listar e concluir pedido em aberto é sempre permitido.
/// </summary>

/// <summary>
/// Configuração da comanda do local (GET/PUT
/// /parking-lots/{id}/menu-orders/settings). No PUT, enabled e
/// validationMode ("code", "tableQr" ou "both") são obrigatórios;
/// codeValidHours omitido/null preserva o atual (1–168 define a
/// validade dos códigos gerados a partir daí; sem validade configurada,
/// o código vale até o dono trocar). hasCode diz se já existe código
/// gerado (o código em si NUNCA volta nesta resposta) e
/// codeExpiresAtUtc é quando o código atual expira (null = não expira
/// ou ainda não há código).
///
/// Pix manual: pixMode "off" (padrão, só pagar no local), "optional"
/// (cliente escolhe) ou "required" (só Pix). A chave NUNCA volta
/// inteira: hasPixKey + pixKeyMasked (ex. "cl***@g***.com",
/// "+55 ** *****-0115"); pixReceiverName/pixReceiverCity voltam como
/// salvos (null = não configurados). No PUT: pixMode/pixReceiverName/
/// pixReceiverCity omitidos preservam (string vazia limpa nome/cidade);
/// pixKey omitida preserva, string vazia ou clearPixKey true apaga a
/// chave (os dois juntos com chave nova é 400). Ligar optional/
/// required exige chave válida + nome + cidade — sem isso, 400. A
/// chave é validada por formato (e-mail, telefone +55, CPF, CNPJ ou
/// aleatória/UUID; validação leve, ver PixKey). Desligar o Pix (off)
/// não apaga a chave. Configurar Pix ligado exige Pro; desligar/
/// limpar é sempre permitido.
/// </summary>
public record MenuOrderSettingsResponse(
    bool Enabled,
    string ValidationMode,
    int? CodeValidHours,
    bool HasCode,
    DateTime? CodeExpiresAtUtc,
    string PixMode,
    bool HasPixKey,
    string? PixKeyMasked,
    string? PixReceiverName,
    string? PixReceiverCity);

/// <summary>PUT da configuração da comanda (ver MenuOrderSettingsResponse).</summary>
public record UpdateMenuOrderSettingsRequest(
    bool? Enabled,
    string? ValidationMode,
    int? CodeValidHours = null,
    string? PixMode = null,
    string? PixKey = null,
    bool? ClearPixKey = null,
    string? PixReceiverName = null,
    string? PixReceiverCity = null);

/// <summary>
/// Resposta de gerar/trocar o código curto do local (POST
/// /parking-lots/{id}/menu-orders/settings/code/regenerate): é a ÚNICA
/// vez que o código aparece — o servidor guarda só o hash. Gerar um
/// novo invalida o anterior e as validações abertas com ele.
/// codeExpiresAtUtc null = vale até trocar.
/// </summary>
public record MenuOrderCodeResponse(
    string Code,
    DateTime? CodeExpiresAtUtc);

/// <summary>
/// Mesa da comanda (GET /parking-lots/{id}/menu-order-tables). O token
/// do QR nunca aparece aqui — só ao criar a mesa e ao regenerar o
/// token. hasToken é sempre true hoje (mesa nasce com token); fica no
/// DTO para a tela não precisar adivinhar.
/// </summary>
public record MenuOrderTableResponse(
    Guid Id,
    string Name,
    bool IsActive,
    bool HasToken,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>Lista de mesas do local, na ordem de criação.</summary>
public record MenuOrderTableListResponse(
    IReadOnlyList<MenuOrderTableResponse> Items);

/// <summary>
/// Criar mesa: name de 1 a 40 caracteres (ex.: "Mesa 1", "Balcão").
/// Teto de 100 mesas por local. A resposta traz o token do QR (única
/// vez) e o caminho do link do QR.
/// </summary>
public record CreateMenuOrderTableRequest(string? Name);

/// <summary>
/// Editar mesa: name e/ou isActive, omitido preserva. Desativar é
/// sempre permitido (pausar); renomear/reativar exige Pro. Mesa
/// inativa não valida ninguém pelo QR.
/// </summary>
public record UpdateMenuOrderTableRequest(
    string? Name,
    bool? IsActive);

/// <summary>
/// Mesa criada ou token regenerado: token é o valor opaco do QR (só
/// aparece nesta resposta; o servidor guarda o hash) e orderUrlPath é
/// o caminho do link que vai no QR impresso
/// (/local/{id}?mesa={token} — o front lê o parâmetro e valida).
/// Regenerar revoga o QR antigo na hora.
/// </summary>
public record MenuOrderTableTokenResponse(
    MenuOrderTableResponse Table,
    string Token,
    string OrderUrlPath);

/// <summary>
/// Estado público da comanda do local (GET
/// /public/parking-lots/{id}/menu-ordering, sem login): enabled só é
/// true quando dá para pedir de verdade (ligado pelo dono, dono
/// Pro/Multi e cardápio com item pedível). unavailableReason explica o
/// false: "disabled" (dono desligou), "plan" (recurso fora do plano do
/// dono) ou "noMenu" (sem item disponível com preço); null quando
/// enabled. tablesEnabled diz se o QR de mesa é uma forma de validação
/// valendo agora (modo permite e há mesa ativa). pixMode é o modo Pix
/// configurado ("off" | "optional" | "required") para a tela oferecer
/// a escolha certa — a chave nunca aparece aqui. Nunca vaza código
/// nem token. Local inexistente/inativo/não aprovado ou sem comida:
/// 404.
/// </summary>
public record PublicMenuOrderingResponse(
    bool Enabled,
    string ValidationMode,
    string? UnavailableReason,
    bool TablesEnabled,
    string PixMode);

/// <summary>
/// Validar que está no local (POST
/// /public/parking-lots/{id}/menu-ordering/validate, logado): informe
/// code (código curto do local) OU tableToken (token do QR da mesa),
/// conforme o modo do local. Sem nenhum dos dois, vale a reserva de
/// mesa confirmada valendo agora (libera automaticamente). Sucesso
/// abre uma sessão de validação de 4 horas vinculada à conta e ao
/// local (e à mesa, no QR); o servidor reconfere a sessão a cada
/// pedido — código trocado/expirado, QR regenerado ou mesa desativada
/// derrubam a sessão antes da hora.
/// </summary>
public record ValidateMenuOrderingRequest(
    string? Code,
    string? TableToken);

/// <summary>
/// Validação aceita: validUntilUtc é até quando a sessão vale e
/// tableName é a mesa validada (null no código e na reserva).
/// </summary>
public record MenuOrderingValidationResponse(
    DateTime ValidUntilUtc,
    string? TableName);

/// <summary>
/// Linha do pedido: item do cardápio, quantidade (1–20), observação
/// opcional (até 200 caracteres, ex.: "sem cebola") e optionIds, os
/// adicionais escolhidos (ids das opções dos grupos DESTE item; sem
/// repetir). O servidor confere grupo a grupo: obrigatório/min/max,
/// opção de outro item ou esgotada é 400. O preço unitário da linha é
/// preço base + soma dos priceDelta escolhidos. Item sem grupo nenhum
/// pede como sempre, sem optionIds.
/// </summary>
public record CreateMenuOrderItemRequest(
    Guid? MenuItemId,
    int? Quantity,
    string? Note,
    IReadOnlyList<Guid>? OptionIds = null);

/// <summary>
/// Fazer o pedido (POST /public/parking-lots/{id}/menu-orders, logado e
/// com validação vigente no local): items de 1 a 30 linhas (quantidade
/// total até 100), note geral opcional até 300 caracteres. Só entra
/// item disponível, com estoque (quando finito) e preço maior que
/// zero — item "consultar" (preço 0) e esgotado são recusados com
/// erro claro. Nome, preço e adicionais são congelados no pedido
/// (snapshot) e o estoque baixa na criação. Sem validação válida, o
/// pedido é recusado.
///
/// paymentChoice: "pix" ou "payAtPlace", conforme o pixMode do local —
/// off: só payAtPlace (pedir pix é 400); required: pix é obrigatório
/// (omitir ou payAtPlace é 400); optional: cliente escolhe, omitido
/// assume payAtPlace. Pedido Pix nasce com pixPayload (copia-e-cola)
/// e pixTxId na resposta.
/// </summary>
public record CreateMenuOrderRequest(
    IReadOnlyList<CreateMenuOrderItemRequest>? Items,
    string? Note,
    string? PaymentChoice = null);

/// <summary>
/// Dividir a conta (POST /me/menu-orders/{id}/split): people de 2 a
/// 20. As partes somam o total exato em centavos (resto nos
/// primeiros) e cada uma ganha Pix próprio se o Pix estiver
/// configurado (senão pixPayload null, acerto no local). Recriar
/// substitui as partes ainda não pagas; se alguma parte já foi avisada
/// ou paga, recriar é 400. Pedido cancelado/recusado ou já pago por
/// inteiro não divide. Não exige o pedido ser Pix.
/// </summary>
public record SplitMenuOrderRequest(int? People);

/// <summary>Recusar/cancelar pedido pelo dono: reason (obrigatório ao recusar).</summary>
public record MenuOrderReasonRequest(string? Reason);

/// <summary>Adicional da linha, congelado no pedido (snapshot).</summary>
public record MenuOrderItemOptionResponse(
    Guid OptionId,
    string GroupName,
    string OptionName,
    decimal PriceDelta);

/// <summary>
/// Linha do pedido já feito, com snapshot de nome/preço (unitPrice já
/// inclui os adicionais) e options escolhidas (vazio = sem adicional).
/// </summary>
public record MenuOrderItemResponse(
    Guid MenuItemId,
    string Name,
    decimal UnitPrice,
    int Quantity,
    string? Note,
    decimal LineTotal,
    IReadOnlyList<MenuOrderItemOptionResponse> Options);

/// <summary>
/// Parte da divisão da conta: index começa em 1, amount em centavos
/// exatos, paymentStatus próprio e Pix próprio quando configurado
/// (pixPayload/pixTxId null = acerto no local).
/// </summary>
public record MenuOrderSplitPartResponse(
    Guid Id,
    int Index,
    decimal Amount,
    string PaymentStatus,
    string? PixPayload,
    string? PixTxId);

/// <summary>
/// Pedido da comanda. status: received → accepted → ready → delivered,
/// ou rejected/cancelled. tableName é a mesa do QR validado (null no
/// código/reserva). rejectionReason traz o motivo da recusa (ou do
/// cancelamento pelo dono). customerName/customerAvatarUrl (foto de
/// perfil do cliente, null sem foto) só vêm na área do dono; na
/// lista do cliente vêm null.
///
/// Pagamento: paymentMethod "pix" | "payAtPlace"; paymentStatus
/// "unpaid" | "awaitingConfirmation" (cliente avisou que pagou o Pix)
/// | "paid" (dono confirmou) | "refundedManual" (dono marcou estorno
/// feito por fora). pixPayload é o copia-e-cola do pedido inteiro
/// (null se não é Pix), gerado do snapshot — trocar a chave do local
/// não muda pedido aberto; pixTxId é o identificador dele.
/// splitPeople/splitParts: divisão da conta (null/vazio = sem
/// divisão); com divisão, paymentStatus é derivado das partes.
/// refundPending true = pedido cancelado/recusado com pagamento
/// avisado/confirmado esperando o dono estornar por fora e marcar
/// (POST .../payment/refund-manual).
/// </summary>
public record MenuOrderResponse(
    Guid Id,
    Guid PlaceId,
    string PlaceName,
    string? TableName,
    string Status,
    IReadOnlyList<MenuOrderItemResponse> Items,
    decimal Total,
    string? Note,
    string? RejectionReason,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    string? CustomerName,
    string PaymentStatus,
    string PaymentMethod,
    string? PixPayload,
    string? PixTxId,
    int? SplitPeople,
    IReadOnlyList<MenuOrderSplitPartResponse> SplitParts,
    bool RefundPending,
    string? CustomerAvatarUrl = null);

/// <summary>Lista de pedidos (fila/histórico do dono ou pedidos do cliente).</summary>
public record MenuOrderListResponse(
    IReadOnlyList<MenuOrderResponse> Items);
