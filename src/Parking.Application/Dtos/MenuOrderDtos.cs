namespace Parking.Application.Dtos;

/// <summary>
/// Comanda digital (pedido pelo cardápio com validação no local), v1 sem
/// pagamento online. Tipos com comida: beachKiosk, bar, pizzeria, cafe
/// e iceCreamShop. Recurso Pro/Multi do dono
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
/// </summary>
public record MenuOrderSettingsResponse(
    bool Enabled,
    string ValidationMode,
    int? CodeValidHours,
    bool HasCode,
    DateTime? CodeExpiresAtUtc);

/// <summary>PUT da configuração da comanda (ver MenuOrderSettingsResponse).</summary>
public record UpdateMenuOrderSettingsRequest(
    bool? Enabled,
    string? ValidationMode,
    int? CodeValidHours = null);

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
/// valendo agora (modo permite e há mesa ativa). Nunca vaza código nem
/// token. Local inexistente/inativo/não aprovado ou sem comida: 404.
/// </summary>
public record PublicMenuOrderingResponse(
    bool Enabled,
    string ValidationMode,
    string? UnavailableReason,
    bool TablesEnabled);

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
/// Linha do pedido: item do cardápio, quantidade (1–20) e observação
/// opcional (até 200 caracteres, ex.: "sem cebola").
/// </summary>
public record CreateMenuOrderItemRequest(
    Guid? MenuItemId,
    int? Quantity,
    string? Note);

/// <summary>
/// Fazer o pedido (POST /public/parking-lots/{id}/menu-orders, logado e
/// com validação vigente no local): items de 1 a 30 linhas (quantidade
/// total até 100), note geral opcional até 300 caracteres. Só entra
/// item disponível com preço maior que zero — item "consultar" (preço
/// 0) é recusado com erro claro, para acertar com o atendente. Nome e
/// preço são congelados no pedido (snapshot). Sem validação válida, o
/// pedido é recusado.
/// </summary>
public record CreateMenuOrderRequest(
    IReadOnlyList<CreateMenuOrderItemRequest>? Items,
    string? Note);

/// <summary>Recusar/cancelar pedido pelo dono: reason (obrigatório ao recusar).</summary>
public record MenuOrderReasonRequest(string? Reason);

/// <summary>Linha do pedido já feito, com snapshot de nome/preço.</summary>
public record MenuOrderItemResponse(
    Guid MenuItemId,
    string Name,
    decimal UnitPrice,
    int Quantity,
    string? Note,
    decimal LineTotal);

/// <summary>
/// Pedido da comanda. status: received → accepted → ready → delivered,
/// ou rejected/cancelled. tableName é a mesa do QR validado (null no
/// código/reserva). rejectionReason traz o motivo da recusa (ou do
/// cancelamento pelo dono). customerName só vem na área do dono; na
/// lista do cliente vem null.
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
    string? CustomerName);

/// <summary>Lista de pedidos (fila/histórico do dono ou pedidos do cliente).</summary>
public record MenuOrderListResponse(
    IReadOnlyList<MenuOrderResponse> Items);
