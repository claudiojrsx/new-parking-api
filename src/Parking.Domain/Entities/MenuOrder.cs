using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Comanda digital (pedido pelo cardápio com validação no local), v1 sem
/// pagamento online: o cliente logado prova que está no local — código
/// curto exibido no balcão/mesa ou QR da mesa —, monta o pedido a partir
/// do cardápio e o dono aceita, prepara, marca pronto e entregue. Vale
/// só para os tipos com comida (<see cref="PlaceType.BeachKiosk"/>,
/// <see cref="PlaceType.Bar"/>, <see cref="PlaceType.Pizzeria"/>,
/// <see cref="PlaceType.Cafe"/> e <see cref="PlaceType.IceCreamShop"/>);
/// estacionamento e estúdio de beleza ficam fora (regra da Application).
/// É recurso Pro/Multi do dono (planFeatures.menuOrdering).
///
/// Peças:
/// - <see cref="MenuOrderSettings"/>: configuração por local (ligado/
///   desligado, modo de validação e o código curto — guardado só como
///   hash, com validade opcional em horas);
/// - <see cref="MenuOrderTable"/>: mesa do local, com token opaco do QR
///   guardado só como hash (regenerar revoga o QR antigo na hora);
/// - <see cref="MenuOrderValidation"/>: sessão de validação do cliente
///   (conta + local + mesa opcional, com expiração) — o servidor confere
///   a sessão, o código/token atual e o modo a cada pedido;
/// - <see cref="MenuOrder"/> + <see cref="MenuOrderItem"/>: o pedido, com
///   snapshot de nome/preço dos itens (editar o cardápio depois não
///   reescreve a comanda).
///
/// Ciclo do pedido (<see cref="MenuOrder.Status"/>, códigos da API):
/// received → accepted (dono aceita/prepara) → ready → delivered;
/// received/accepted → rejected (dono recusa, com motivo);
/// received → cancelled (cliente, só antes do aceite);
/// received/accepted/ready → cancelled (dono, motivo opcional).
/// delivered/rejected/cancelled são finais. Transição inválida é 400.
/// </summary>
public static class MenuOrderValidationModes
{
    /// <summary>Só o código curto do local.</summary>
    public const string Code = "code";
    /// <summary>Só o QR da mesa.</summary>
    public const string TableQr = "tableQr";
    /// <summary>Código curto ou QR da mesa (padrão).</summary>
    public const string Both = "both";

    public static readonly IReadOnlyList<string> All = [Code, TableQr, Both];

    public static bool AllowsCode(string mode) => mode is Code or Both;
    public static bool AllowsTableQr(string mode) => mode is TableQr or Both;
}

/// <summary>
/// Configuração da comanda digital de um local (uma linha por local,
/// criada na primeira configuração; sem linha = desligado, modo both).
/// O código curto NUNCA é gravado em claro: só o hash
/// (<see cref="CodeHash"/>), calculado na Application. O código em claro
/// aparece uma única vez, na resposta de gerar/trocar. Validade:
/// <see cref="CodeValidHours"/> null = o código vale até o dono trocar;
/// preenchido (1–168h), cada código gerado expira
/// <see cref="CodeExpiresAtUtc"/> = geração + horas. Trocar o código
/// invalida na hora as sessões de validação abertas com o código antigo
/// (a sessão guarda o hash que validou e o servidor compara).
/// </summary>
public class MenuOrderSettings
{
    private MenuOrderSettings() { } // EF Core

    private MenuOrderSettings(Guid parkingLotId, DateTime nowUtc)
    {
        ParkingLotId = parkingLotId;
        Enabled = false;
        ValidationMode = MenuOrderValidationModes.Both;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Local dono da configuração (PK e FK).</summary>
    public Guid ParkingLotId { get; private set; }
    /// <summary>Pedidos pelo cardápio ligados neste local?</summary>
    public bool Enabled { get; private set; }
    /// <summary>"code", "tableQr" ou "both" (ver MenuOrderValidationModes).</summary>
    public string ValidationMode { get; private set; } =
        MenuOrderValidationModes.Both;
    /// <summary>Hash do código curto atual; null = ainda não gerou código.</summary>
    public string? CodeHash { get; private set; }
    /// <summary>Quando o código atual expira; null = vale até trocar.</summary>
    public DateTime? CodeExpiresAtUtc { get; private set; }
    /// <summary>
    /// Validade configurada do código, em horas (1–168); null = sem
    /// expiração (vale até trocar). Vale para os códigos gerados a
    /// partir da configuração — mudar as horas não encurta nem estica o
    /// código que já está valendo.
    /// </summary>
    public int? CodeValidHours { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    public const int MinCodeValidHours = 1;
    public const int MaxCodeValidHours = 168;
    public const int MaxValidationModeLength = 20;
    public const int MaxCodeHashLength = 128;

    public static MenuOrderSettings Create(Guid parkingLotId, DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        return new MenuOrderSettings(parkingLotId,
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    public void Update(bool enabled, string validationMode,
        int? codeValidHours, DateTime nowUtc)
    {
        if (!MenuOrderValidationModes.All.Contains(validationMode))
            throw new DomainException(
                "Modo de validação inválido. Use code, tableQr ou both.");
        if (codeValidHours is { } hours
            && hours is < MinCodeValidHours or > MaxCodeValidHours)
            throw new DomainException(
                $"A validade do código deve ser de {MinCodeValidHours} a " +
                $"{MaxCodeValidHours} horas.");
        Enabled = enabled;
        ValidationMode = validationMode;
        CodeValidHours = codeValidHours;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Grava o hash do código novo (o claro só existe na resposta que o
    /// gerou) e a expiração conforme <see cref="CodeValidHours"/>.
    /// </summary>
    public void SetCode(string codeHash, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(codeHash)
            || codeHash.Length > MaxCodeHashLength)
            throw new DomainException("Código do local inválido.");
        var now = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        CodeHash = codeHash;
        CodeExpiresAtUtc = CodeValidHours is { } hours
            ? now.AddHours(hours)
            : null;
        UpdatedAtUtc = now;
    }

    /// <summary>O código atual existe e ainda não expirou?</summary>
    public bool HasUsableCode(DateTime nowUtc) =>
        CodeHash is not null
        && (CodeExpiresAtUtc is null || CodeExpiresAtUtc > nowUtc);
}

/// <summary>
/// Mesa do local para a comanda digital: nome/número que o dono escolhe
/// ("Mesa 1", "Balcão", "Varanda 3") e o token opaco do QR impresso
/// nela, guardado só como hash SHA-256 (<see cref="TokenHash"/>). O
/// token em claro aparece só ao criar a mesa e ao regenerar — regenerar
/// revoga o QR antigo na hora (inclusive sessões abertas com ele).
/// Mesa inativa não valida ninguém (o QR dela para de funcionar sem
/// precisar trocar o papel); excluir a mesa idem. Teto de 100 mesas
/// por local (regra da Application).
/// </summary>
public class MenuOrderTable
{
    private MenuOrderTable() { } // EF Core

    private MenuOrderTable(Guid parkingLotId, string name, string tokenHash,
        DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        Name = name;
        TokenHash = tokenHash;
        IsActive = true;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    /// <summary>Nome/número da mesa como o dono chama (1–40 caracteres).</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>Hash SHA-256 (hex) do token do QR; o token nunca é gravado.</summary>
    public string TokenHash { get; private set; } = string.Empty;
    /// <summary>false = mesa fora de uso: o QR dela não valida.</summary>
    public bool IsActive { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    public const int MinNameLength = 1;
    public const int MaxNameLength = 40;
    public const int MaxTokenHashLength = 64;
    /// <summary>Teto de mesas por local.</summary>
    public const int MaxTablesPerPlace = 100;

    public static MenuOrderTable Create(Guid parkingLotId, string name,
        string tokenHash, DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        return new MenuOrderTable(parkingLotId, ValidateName(name),
            ValidateTokenHash(tokenHash),
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    public void Rename(string name, DateTime nowUtc)
    {
        Name = ValidateName(name);
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    public void SetActive(bool isActive, DateTime nowUtc)
    {
        IsActive = isActive;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Troca o token do QR (o antigo deixa de validar na hora).</summary>
    public void SetTokenHash(string tokenHash, DateTime nowUtc)
    {
        TokenHash = ValidateTokenHash(tokenHash);
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    private static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is < MinNameLength or > MaxNameLength)
            throw new DomainException(
                $"Nome da mesa deve ter de {MinNameLength} a " +
                $"{MaxNameLength} caracteres.");
        return trimmed;
    }

    private static string ValidateTokenHash(string? tokenHash)
    {
        var trimmed = tokenHash?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > MaxTokenHashLength)
            throw new DomainException("Token da mesa inválido.");
        return trimmed;
    }
}

/// <summary>
/// Sessão de validação da comanda: prova, por algumas horas, que a conta
/// está no local. Nasce quando o cliente informa o código curto certo,
/// lê o QR de uma mesa ativa ou tem reserva de mesa confirmada valendo
/// agora (método <see cref="MethodReservation"/>). Guarda o hash que
/// validou (código ou token da mesa) para o servidor reconferir a cada
/// pedido: código trocado/expirado, QR regenerado, mesa desativada ou
/// excluída e modo de validação mudado derrubam a sessão mesmo antes da
/// expiração. <see cref="TableId"/> é referência denormalizada sem FK
/// (mesa excluída = sessão inválida na conferência, sem travar a
/// exclusão); <see cref="TableName"/> é o snapshot exibido no pedido.
/// </summary>
public class MenuOrderValidation
{
    public const string MethodCode = "code";
    public const string MethodTableQr = "tableQr";
    public const string MethodReservation = "reservation";

    private MenuOrderValidation() { } // EF Core

    private MenuOrderValidation(Guid userId, Guid parkingLotId, string method,
        Guid? tableId, string? tableName, string? credentialHash,
        DateTime createdAtUtc, DateTime expiresAtUtc)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        ParkingLotId = parkingLotId;
        Method = method;
        TableId = tableId;
        TableName = tableName;
        CredentialHash = credentialHash;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid ParkingLotId { get; private set; }
    /// <summary>"code", "tableQr" ou "reservation".</summary>
    public string Method { get; private set; } = string.Empty;
    /// <summary>Mesa validada (só no QR); denormalizado, sem FK.</summary>
    public Guid? TableId { get; private set; }
    /// <summary>Snapshot do nome da mesa validada.</summary>
    public string? TableName { get; private set; }
    /// <summary>
    /// Hash que validou: o hash do código do local ou o hash do token da
    /// mesa no ato da validação; null na reserva. Comparado com o atual
    /// a cada pedido.
    /// </summary>
    public string? CredentialHash { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }

    public User? User { get; private set; }
    public ParkingLot? ParkingLot { get; private set; }

    public const int MaxMethodLength = 20;
    public const int MaxCredentialHashLength = 128;

    public static MenuOrderValidation Create(Guid userId, Guid parkingLotId,
        string method, Guid? tableId, string? tableName,
        string? credentialHash, DateTime nowUtc, DateTime expiresAtUtc)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        if (method is not (MethodCode or MethodTableQr or MethodReservation))
            throw new DomainException("Forma de validação inválida.");
        if (credentialHash is { Length: > MaxCredentialHashLength })
            throw new DomainException("Validação inválida.");
        return new MenuOrderValidation(userId, parkingLotId, method, tableId,
            string.IsNullOrWhiteSpace(tableName) ? null : tableName.Trim(),
            credentialHash,
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc),
            DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc));
    }

    public bool IsExpired(DateTime nowUtc) => ExpiresAtUtc <= nowUtc;
}

/// <summary>
/// Pedido da comanda digital: itens do cardápio com snapshot de nome e
/// preço, total fechado no ato, mesa (snapshot do nome) quando a
/// validação foi por QR e o ciclo de status descrito no resumo do
/// arquivo. Sem pagamento online na v1: o acerto é no local, como uma
/// comanda de papel. <see cref="TableId"/> é denormalizado sem FK — o
/// histórico sobrevive à exclusão da mesa pelo nome congelado.
/// </summary>
public class MenuOrder
{
    public const string StatusReceived = "received";
    public const string StatusAccepted = "accepted";
    public const string StatusReady = "ready";
    public const string StatusDelivered = "delivered";
    public const string StatusRejected = "rejected";
    public const string StatusCancelled = "cancelled";

    /// <summary>Todos os status válidos (filtro da lista do dono).</summary>
    public static readonly IReadOnlyList<string> AllStatuses =
    [
        StatusReceived, StatusAccepted, StatusReady, StatusDelivered,
        StatusRejected, StatusCancelled,
    ];

    /// <summary>Status em aberto (fila do dono / teto anti-spam).</summary>
    public static readonly IReadOnlyList<string> OpenStatuses =
        [StatusReceived, StatusAccepted, StatusReady];

    public const int MaxNoteLength = 300;
    public const int MaxStatusReasonLength = 500;
    public const int MaxTableNameLength = MenuOrderTable.MaxNameLength;
    public const int MaxPlaceNameLength = 160;

    private MenuOrder() { } // EF Core

    private MenuOrder(Guid parkingLotId, string placeName, Guid userId,
        Guid? tableId, string? tableName, string? note, decimal total,
        DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        PlaceName = placeName;
        UserId = userId;
        TableId = tableId;
        TableName = tableName;
        Note = note;
        Total = total;
        Status = StatusReceived;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    /// <summary>Nome do local congelado no pedido (histórico do cliente).</summary>
    public string PlaceName { get; private set; } = string.Empty;
    /// <summary>Conta que pediu (nunca o dono do local).</summary>
    public Guid UserId { get; private set; }
    /// <summary>Mesa do QR validado; denormalizado, sem FK.</summary>
    public Guid? TableId { get; private set; }
    /// <summary>Snapshot do nome da mesa; null no código/reserva.</summary>
    public string? TableName { get; private set; }
    public string Status { get; private set; } = StatusReceived;
    /// <summary>Observação geral do pedido (até 300 caracteres).</summary>
    public string? Note { get; private set; }
    /// <summary>
    /// Motivo da recusa (obrigatório ao recusar) ou do cancelamento pelo
    /// dono (opcional); null nos demais casos. Na API vai como
    /// rejectionReason.
    /// </summary>
    public string? StatusReason { get; private set; }
    /// <summary>Total do pedido no ato (soma dos snapshots).</summary>
    public decimal Total { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    /// <summary>Última decisão (aceitar/pronto/entregue/recusar/cancelar).</summary>
    public DateTime? DecidedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }
    public User? User { get; private set; }
    public ICollection<MenuOrderItem> Items { get; private set; } =
        new List<MenuOrderItem>();

    public static MenuOrder Create(Guid parkingLotId, string placeName,
        Guid userId, Guid? tableId, string? tableName, string? note,
        decimal total, DateTime nowUtc)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        if (total <= 0)
            throw new DomainException("O total do pedido deve ser maior que zero.");
        var trimmedPlace = placeName?.Trim() ?? string.Empty;
        if (trimmedPlace.Length == 0)
            throw new DomainException("Nome do local é obrigatório.");
        if (trimmedPlace.Length > MaxPlaceNameLength)
            trimmedPlace = trimmedPlace[..MaxPlaceNameLength];
        return new MenuOrder(parkingLotId, trimmedPlace, userId, tableId,
            string.IsNullOrWhiteSpace(tableName) ? null : tableName.Trim(),
            ValidateNote(note), total,
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    /// <summary>Dono aceita (começa a preparar): só de received.</summary>
    public void Accept(DateTime nowUtc) =>
        Transition(StatusReceived, StatusAccepted, nowUtc,
            "Só dá para aceitar um pedido que acabou de chegar.");

    /// <summary>Dono marca pronto: só de accepted.</summary>
    public void MarkReady(DateTime nowUtc) =>
        Transition(StatusAccepted, StatusReady, nowUtc,
            "Só dá para marcar como pronto um pedido aceito.");

    /// <summary>Dono marca entregue: só de ready.</summary>
    public void Deliver(DateTime nowUtc) =>
        Transition(StatusReady, StatusDelivered, nowUtc,
            "Só dá para entregar um pedido marcado como pronto.");

    /// <summary>Dono recusa com motivo: de received ou accepted.</summary>
    public void Reject(string? reason, DateTime nowUtc)
    {
        if (Status is not (StatusReceived or StatusAccepted))
            throw InvalidTransition(
                "Só dá para recusar um pedido recebido ou aceito.");
        StatusReason = ValidateReason(reason, required: true);
        ApplyStatus(StatusRejected, nowUtc);
    }

    /// <summary>Cliente cancela: só antes do aceite (received).</summary>
    public void CancelByCustomer(DateTime nowUtc)
    {
        if (Status != StatusReceived)
            throw InvalidTransition(
                "Este pedido já foi aceito pelo local e não pode mais " +
                "ser cancelado por aqui. Fale com o atendente.");
        ApplyStatus(StatusCancelled, nowUtc);
    }

    /// <summary>Dono cancela (motivo opcional): de qualquer status aberto.</summary>
    public void CancelByOwner(string? reason, DateTime nowUtc)
    {
        if (!OpenStatuses.Contains(Status))
            throw InvalidTransition(
                "Só dá para cancelar um pedido ainda em aberto.");
        StatusReason = ValidateReason(reason, required: false);
        ApplyStatus(StatusCancelled, nowUtc);
    }

    private void Transition(string from, string to, DateTime nowUtc,
        string message)
    {
        if (Status != from)
            throw InvalidTransition(message);
        ApplyStatus(to, nowUtc);
    }

    private void ApplyStatus(string status, DateTime nowUtc)
    {
        Status = status;
        var now = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        UpdatedAtUtc = now;
        DecidedAtUtc = now;
    }

    private DomainException InvalidTransition(string message) =>
        new($"{message} (Situação atual do pedido: {StatusLabel(Status)}.)");

    /// <summary>Rótulo em português do status, para mensagens ao usuário.</summary>
    public static string StatusLabel(string status) => status switch
    {
        StatusReceived => "recebido",
        StatusAccepted => "aceito",
        StatusReady => "pronto",
        StatusDelivered => "entregue",
        StatusRejected => "recusado",
        StatusCancelled => "cancelado",
        _ => status,
    };

    private static string? ValidateNote(string? note)
    {
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmed is { Length: > MaxNoteLength })
            throw new DomainException(
                $"A observação do pedido deve ter no máximo " +
                $"{MaxNoteLength} caracteres.");
        return trimmed;
    }

    private static string? ValidateReason(string? reason, bool required)
    {
        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (required && trimmed is null)
            throw new DomainException(
                "Informe o motivo da recusa para o cliente saber o que houve.");
        if (trimmed is { Length: > MaxStatusReasonLength })
            throw new DomainException(
                $"O motivo deve ter no máximo {MaxStatusReasonLength} caracteres.");
        return trimmed;
    }
}

/// <summary>
/// Linha do pedido: snapshot do item do cardápio (nome e preço no ato),
/// quantidade e observação. <see cref="MenuItemId"/> é denormalizado
/// sem FK de propósito — excluir/editar o item do cardápio não apaga
/// nem reescreve comandas já feitas (mesmo desenho do snapshot de
/// serviço da agenda do estúdio, sem o custo de FK Restrict no SQL
/// Server).
/// </summary>
public class MenuOrderItem
{
    public const int MaxNameLength = MenuItem.MaxNameLength;
    public const int MaxNoteLength = 200;
    public const int MinQuantity = 1;
    public const int MaxQuantity = 20;

    private MenuOrderItem() { } // EF Core

    private MenuOrderItem(Guid menuOrderId, Guid menuItemId, string name,
        decimal unitPrice, int quantity, string? note)
    {
        Id = Guid.NewGuid();
        MenuOrderId = menuOrderId;
        MenuItemId = menuItemId;
        Name = name;
        UnitPrice = unitPrice;
        Quantity = quantity;
        Note = note;
    }

    public Guid Id { get; private set; }
    public Guid MenuOrderId { get; private set; }
    /// <summary>Item do cardápio no ato do pedido (denormalizado, sem FK).</summary>
    public Guid MenuItemId { get; private set; }
    /// <summary>Snapshot do nome do item.</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>Snapshot do preço unitário (sempre maior que zero).</summary>
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
    /// <summary>Observação da linha (ex.: "sem cebola"), até 200 caracteres.</summary>
    public string? Note { get; private set; }
    /// <summary>Total da linha (preço unitário × quantidade).</summary>
    public decimal LineTotal => UnitPrice * Quantity;

    public MenuOrder? MenuOrder { get; private set; }

    public static MenuOrderItem Create(Guid menuOrderId, Guid menuItemId,
        string name, decimal unitPrice, int quantity, string? note)
    {
        if (menuOrderId == Guid.Empty)
            throw new DomainException("Pedido é obrigatório.");
        if (menuItemId == Guid.Empty)
            throw new DomainException("Item do cardápio é obrigatório.");
        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length == 0 || trimmedName.Length > MaxNameLength)
            throw new DomainException("Nome do item do pedido inválido.");
        if (unitPrice <= 0)
            throw new DomainException(
                "Item com preço a consultar não entra no pedido pelo aplicativo.");
        if (quantity is < MinQuantity or > MaxQuantity)
            throw new DomainException(
                $"A quantidade de cada item deve ser de {MinQuantity} a " +
                $"{MaxQuantity}.");
        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote is { Length: > MaxNoteLength })
            throw new DomainException(
                $"A observação do item deve ter no máximo " +
                $"{MaxNoteLength} caracteres.");
        return new MenuOrderItem(menuOrderId, menuItemId, trimmedName,
            unitPrice, quantity, trimmedNote);
    }
}
