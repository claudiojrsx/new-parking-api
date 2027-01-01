using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Comanda digital (pedido pelo cardápio com validação no local): o
/// cliente logado prova que está no local — código
/// curto exibido no balcão/mesa ou QR da mesa —, monta o pedido a partir
/// do cardápio e o dono aceita, prepara, marca pronto e entregue. Vale
/// só para os tipos com comida (<see cref="PlaceType.BeachKiosk"/>,
/// <see cref="PlaceType.Bar"/>, <see cref="PlaceType.Pizzeria"/>,
/// <see cref="PlaceType.Cafe"/>, <see cref="PlaceType.IceCreamShop"/>,
/// <see cref="PlaceType.Bakery"/> e <see cref="PlaceType.Steakhouse"/>);
/// estacionamento, estúdio de beleza e perfumaria ficam fora (regra da Application).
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
///   snapshot de nome/preço dos itens e dos adicionais escolhidos
///   (<see cref="MenuOrderItemOption"/>; editar o cardápio depois não
///   reescreve a comanda), baixa/devolução de estoque finito e o
///   pagamento: Pix MANUAL sem PSP (copia-e-cola gerado do snapshot da
///   chave do dono, cliente avisa que pagou, dono confirma no banco
///   dele — sem webhook, sem confirmação automática, estorno manual)
///   ou pagar no local, com divisão opcional em partes
///   (<see cref="MenuOrderSplitPart"/>, cada uma com Pix próprio).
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
/// Modo Pix manual da comanda, por local: "off" (só pagar no local,
/// padrão), "optional" (cliente escolhe Pix ou no local) e "required"
/// (só Pix). Ligar optional/required exige chave + nome + cidade do
/// recebedor configurados (validação na Application). Pix manual, sem
/// PSP: o sistema gera o copia-e-cola, o cliente paga no banco dele e
/// avisa, o dono confere no banco dele e confirma — nada é confirmado
/// automaticamente e estorno é manual, fora do sistema.
/// </summary>
public static class MenuOrderPixModes
{
    public const string Off = "off";
    public const string Optional = "optional";
    public const string Required = "required";

    public static readonly IReadOnlyList<string> All = [Off, Optional, Required];
}

/// <summary>Como o pedido vai ser pago: Pix manual ou no local (balcão/mesa).</summary>
public static class MenuOrderPaymentMethods
{
    public const string Pix = "pix";
    public const string PayAtPlace = "payAtPlace";

    public static readonly IReadOnlyList<string> All = [Pix, PayAtPlace];
}

/// <summary>
/// Situação do pagamento do pedido (e de cada parte da divisão):
/// unpaid → awaitingConfirmation (cliente avisou que pagou o Pix) →
/// paid (dono confirmou); paid/awaitingConfirmation →
/// refundedManual (dono marcou que estornou por fora). Com divisão, o
/// status do pedido é DERIVADO das partes (todas paid = paid; alguma
/// awaiting e nenhuma unpaid = awaitingConfirmation; senão unpaid),
/// salvo refundedManual, que fica até o dono... não volta: estorno
/// marcado é final para o pagamento daquele pedido.
/// </summary>
public static class MenuOrderPaymentStatuses
{
    public const string Unpaid = "unpaid";
    public const string AwaitingConfirmation = "awaitingConfirmation";
    public const string Paid = "paid";
    public const string RefundedManual = "refundedManual";

    public static readonly IReadOnlyList<string> All =
        [Unpaid, AwaitingConfirmation, Paid, RefundedManual];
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
        PixMode = MenuOrderPixModes.Off;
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
    /// <summary>"off", "optional" ou "required" (ver MenuOrderPixModes).</summary>
    public string PixMode { get; private set; } = MenuOrderPixModes.Off;
    /// <summary>
    /// Chave Pix do dono (normalizada pela Application). É dado de
    /// recebimento, não segredo de acesso — mas a API só devolve
    /// mascarada e nunca grava em log. Null = sem chave configurada.
    /// </summary>
    public string? PixKey { get; private set; }
    /// <summary>Nome do recebedor como vai no payload Pix (normalizado ao gerar).</summary>
    public string? PixReceiverName { get; private set; }
    /// <summary>Cidade do recebedor como vai no payload Pix.</summary>
    public string? PixReceiverCity { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }

    public const int MinCodeValidHours = 1;
    public const int MaxCodeValidHours = 168;
    public const int MaxValidationModeLength = 20;
    public const int MaxCodeHashLength = 128;
    public const int MaxPixModeLength = 20;
    /// <summary>Chave Pix tem no máximo 77 caracteres no padrão do BCB.</summary>
    public const int MaxPixKeyLength = 77;
    public const int MaxPixReceiverNameLength = 100;
    public const int MaxPixReceiverCityLength = 60;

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
    /// Grava a configuração Pix já resolvida pela Application (omitido
    /// preserva, limpar é explícito lá). Invariante daqui: modo ligado
    /// (optional/required) exige chave, nome e cidade — sem isso o
    /// copia-e-cola não nasce. Desligar (off) NÃO apaga a chave: o
    /// dono religa depois sem redigitar; apagar é limpar a chave com
    /// o modo off.
    /// </summary>
    public void UpdatePix(string pixMode, string? pixKey,
        string? pixReceiverName, string? pixReceiverCity, DateTime nowUtc)
    {
        if (!MenuOrderPixModes.All.Contains(pixMode))
            throw new DomainException(
                "Modo Pix inválido. Use off, optional ou required.");
        var key = string.IsNullOrWhiteSpace(pixKey) ? null : pixKey.Trim();
        var name = string.IsNullOrWhiteSpace(pixReceiverName)
            ? null : pixReceiverName.Trim();
        var city = string.IsNullOrWhiteSpace(pixReceiverCity)
            ? null : pixReceiverCity.Trim();
        if (key is { Length: > MaxPixKeyLength })
            throw new DomainException(
                $"A chave Pix deve ter no máximo {MaxPixKeyLength} caracteres.");
        if (name is { Length: > MaxPixReceiverNameLength })
            throw new DomainException(
                $"O nome do recebedor Pix deve ter no máximo " +
                $"{MaxPixReceiverNameLength} caracteres.");
        if (city is { Length: > MaxPixReceiverCityLength })
            throw new DomainException(
                $"A cidade do recebedor Pix deve ter no máximo " +
                $"{MaxPixReceiverCityLength} caracteres.");
        if (pixMode != MenuOrderPixModes.Off
            && (key is null || name is null || city is null))
            throw new DomainException(
                "Para ligar o Pix, informe a chave, o nome do recebedor " +
                "e a cidade do recebedor.");
        PixMode = pixMode;
        PixKey = key;
        PixReceiverName = name;
        PixReceiverCity = city;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Pix ligado e com dados completos para gerar copia-e-cola?</summary>
    public bool HasUsablePix =>
        PixMode != MenuOrderPixModes.Off
        && PixKey is not null && PixReceiverName is not null
        && PixReceiverCity is not null;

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
/// Pedido da comanda digital: itens do cardápio com snapshot de nome,
/// preço e adicionais, total fechado no ato, mesa (snapshot do nome)
/// quando a validação foi por QR e o ciclo de status descrito no
/// resumo do arquivo. Pagamento: Pix manual (snapshot de
/// chave/nome/cidade/valor/txid congelado no pedido — trocar a chave
/// do local depois NÃO muda pedido aberto) ou pagar no local, com
/// divisão opcional em partes. <see cref="TableId"/> é denormalizado
/// sem FK — o histórico sobrevive à exclusão da mesa pelo nome
/// congelado.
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
    public const int MaxPaymentMethodLength = 20;
    public const int MaxPaymentStatusLength = 30;
    public const int MaxPixTxIdLength = 25;
    /// <summary>Divisão da conta: de 2 a 20 pessoas.</summary>
    public const int MinSplitPeople = 2;
    public const int MaxSplitPeople = 20;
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
    /// <summary>"pix" ou "payAtPlace" (ver MenuOrderPaymentMethods).</summary>
    public string PaymentMethod { get; private set; } =
        MenuOrderPaymentMethods.PayAtPlace;
    /// <summary>
    /// Situação do pagamento (ver MenuOrderPaymentStatuses). Com
    /// divisão, é derivada das partes a cada mudança de parte.
    /// </summary>
    public string PaymentStatus { get; private set; } =
        MenuOrderPaymentStatuses.Unpaid;
    /// <summary>Snapshot da chave Pix do ato do pedido; null = pagar no local.</summary>
    public string? PixKey { get; private set; }
    /// <summary>Snapshot do nome do recebedor Pix.</summary>
    public string? PixReceiverName { get; private set; }
    /// <summary>Snapshot da cidade do recebedor Pix.</summary>
    public string? PixReceiverCity { get; private set; }
    /// <summary>Valor do Pix do pedido inteiro (snapshot; = Total no ato).</summary>
    public decimal? PixAmount { get; private set; }
    /// <summary>Txid do Pix do pedido inteiro (alfanumérico, até 25).</summary>
    public string? PixTxId { get; private set; }
    /// <summary>Em quantas pessoas a conta foi dividida; null = sem divisão.</summary>
    public int? SplitPeople { get; private set; }
    /// <summary>
    /// Estoque já encerrado para este pedido: devolvido no
    /// cancelar/recusar OU baixado em definitivo na entrega. É a
    /// trava de "devolve uma única vez".
    /// </summary>
    public bool StockSettled { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    /// <summary>Última decisão (aceitar/pronto/entregue/recusar/cancelar).</summary>
    public DateTime? DecidedAtUtc { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }
    public User? User { get; private set; }
    public ICollection<MenuOrderItem> Items { get; private set; } =
        new List<MenuOrderItem>();
    /// <summary>Partes da divisão da conta (vazio = sem divisão).</summary>
    public ICollection<MenuOrderSplitPart> SplitParts { get; private set; } =
        new List<MenuOrderSplitPart>();

    /// <summary>
    /// Estorno manual pendente: pedido cancelado/recusado com
    /// pagamento (inteiro ou alguma parte) já avisado/confirmado e
    /// ainda não marcado como estornado pelo dono. Calculado.
    /// </summary>
    public bool RefundPending =>
        Status is StatusCancelled or StatusRejected
        && PaymentStatus != MenuOrderPaymentStatuses.RefundedManual
        && (PaymentStatus is MenuOrderPaymentStatuses.Paid
                or MenuOrderPaymentStatuses.AwaitingConfirmation
            || SplitParts.Any(part => part.PaymentStatus is
                MenuOrderPaymentStatuses.Paid
                or MenuOrderPaymentStatuses.AwaitingConfirmation));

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

    /// <summary>
    /// Congela o pagamento Pix do pedido inteiro no ato da criação
    /// (snapshot de chave/nome/cidade/valor/txid). Sem isto o pedido é
    /// pagar no local. Chamado uma única vez, logo após Create.
    /// </summary>
    public void SetPixPayment(string pixKey, string pixReceiverName,
        string pixReceiverCity, decimal amount, string pixTxId,
        DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(pixKey)
            || string.IsNullOrWhiteSpace(pixReceiverName)
            || string.IsNullOrWhiteSpace(pixReceiverCity))
            throw new DomainException("Dados do Pix do pedido incompletos.");
        if (amount <= 0)
            throw new DomainException("Valor do Pix deve ser maior que zero.");
        ValidateTxId(pixTxId);
        PaymentMethod = MenuOrderPaymentMethods.Pix;
        PixKey = pixKey.Trim();
        PixReceiverName = pixReceiverName.Trim();
        PixReceiverCity = pixReceiverCity.Trim();
        PixAmount = amount;
        PixTxId = pixTxId.Trim();
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Cliente avisou que pagou o Pix: unpaid → awaitingConfirmation.</summary>
    public void ClaimPixPaid(DateTime nowUtc)
    {
        if (PaymentMethod != MenuOrderPaymentMethods.Pix)
            throw new DomainException(
                "Este pedido é para pagar no local, sem Pix para avisar.");
        if (SplitParts.Count > 0)
            throw new DomainException(
                "Este pedido está dividido: avise o pagamento de cada " +
                "parte, não do pedido inteiro.");
        if (Status is StatusCancelled or StatusRejected)
            throw new DomainException(
                "Este pedido foi encerrado e não aceita aviso de pagamento.");
        if (PaymentStatus != MenuOrderPaymentStatuses.Unpaid)
            throw new DomainException(PaymentStatus switch
            {
                MenuOrderPaymentStatuses.AwaitingConfirmation =>
                    "Você já avisou o pagamento deste Pix. Aguarde o " +
                    "local confirmar.",
                MenuOrderPaymentStatuses.Paid =>
                    "Este pedido já está marcado como pago.",
                _ => "O pagamento deste pedido já foi encerrado.",
            });
        PaymentStatus = MenuOrderPaymentStatuses.AwaitingConfirmation;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Dono confirma o recebimento (conferiu no banco dele, ou recebeu
    /// no balcão): unpaid/awaitingConfirmation → paid. Com divisão,
    /// confirma parte a parte.
    /// </summary>
    public void ConfirmPayment(DateTime nowUtc)
    {
        if (SplitParts.Count > 0)
            throw new DomainException(
                "Este pedido está dividido: confirme o pagamento de " +
                "cada parte.");
        if (Status is StatusCancelled or StatusRejected)
            throw new DomainException(
                "Pedido cancelado/recusado não se confirma como pago: " +
                "se o dinheiro entrou, marque o estorno manual.");
        if (PaymentStatus is not (MenuOrderPaymentStatuses.Unpaid
                or MenuOrderPaymentStatuses.AwaitingConfirmation))
            throw new DomainException(PaymentStatus
                == MenuOrderPaymentStatuses.Paid
                ? "Este pedido já está marcado como pago."
                : "O pagamento deste pedido já foi encerrado.");
        PaymentStatus = MenuOrderPaymentStatuses.Paid;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Dono marca que estornou por fora (Pix de volta, dinheiro no
    /// balcão): paid/awaitingConfirmation → refundedManual. Vale
    /// também com divisão e em pedido cancelado/recusado — é assim
    /// que o estorno pendente se encerra.
    /// </summary>
    public void MarkRefundedManual(DateTime nowUtc)
    {
        var anyPartPaidOrAwaiting = SplitParts.Any(part =>
            part.PaymentStatus is MenuOrderPaymentStatuses.Paid
                or MenuOrderPaymentStatuses.AwaitingConfirmation);
        if (PaymentStatus is not (MenuOrderPaymentStatuses.Paid
                or MenuOrderPaymentStatuses.AwaitingConfirmation)
            && !anyPartPaidOrAwaiting)
            throw new DomainException(
                "Não há pagamento avisado ou confirmado neste pedido " +
                "para marcar como estornado.");
        if (PaymentStatus == MenuOrderPaymentStatuses.RefundedManual)
            throw new DomainException(
                "Este pedido já está marcado como estornado.");
        PaymentStatus = MenuOrderPaymentStatuses.RefundedManual;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Recalcula o status do pagamento a partir das partes da divisão
    /// (todas paid = paid; alguma awaiting e nenhuma unpaid =
    /// awaitingConfirmation; senão unpaid). refundedManual é final e
    /// não é sobrescrito. Sem partes, não mexe.
    /// </summary>
    public void RefreshPaymentStatusFromSplit(DateTime nowUtc)
    {
        if (SplitParts.Count == 0
            || PaymentStatus == MenuOrderPaymentStatuses.RefundedManual)
            return;
        PaymentStatus =
            SplitParts.All(p => p.PaymentStatus
                == MenuOrderPaymentStatuses.Paid)
                ? MenuOrderPaymentStatuses.Paid
                : SplitParts.Any(p => p.PaymentStatus
                        == MenuOrderPaymentStatuses.AwaitingConfirmation)
                    && SplitParts.All(p => p.PaymentStatus
                        != MenuOrderPaymentStatuses.Unpaid)
                    ? MenuOrderPaymentStatuses.AwaitingConfirmation
                    : MenuOrderPaymentStatuses.Unpaid;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Registra a divisão (a Application cria as partes).</summary>
    public void SetSplitPeople(int people, DateTime nowUtc)
    {
        if (people is < MinSplitPeople or > MaxSplitPeople)
            throw new DomainException(
                $"A divisão deve ser de {MinSplitPeople} a " +
                $"{MaxSplitPeople} pessoas.");
        SplitPeople = people;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Marca o estoque do pedido como encerrado (devolvido ou entregue).</summary>
    public void MarkStockSettled() => StockSettled = true;

    internal static void ValidateTxId(string? pixTxId)
    {
        var txid = pixTxId?.Trim() ?? string.Empty;
        if (txid.Length is < 1 or > MaxPixTxIdLength
            || txid.Any(c => !char.IsAsciiLetterOrDigit(c)))
            throw new DomainException("Identificador do Pix (txid) inválido.");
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
    /// <summary>
    /// O estoque finito deste item foi baixado na criação do pedido?
    /// Só linha baixada devolve no cancelar/recusar — item que era
    /// ilimitado no pedido e virou finito depois não ganha estoque
    /// fantasma na devolução.
    /// </summary>
    public bool StockDecremented { get; private set; }
    /// <summary>Total da linha (preço unitário × quantidade).</summary>
    public decimal LineTotal => UnitPrice * Quantity;

    public MenuOrder? MenuOrder { get; private set; }

    /// <summary>Marca que a baixa de estoque desta linha aconteceu.</summary>
    public void MarkStockDecremented() => StockDecremented = true;

    /// <summary>Adicionais escolhidos nesta linha (snapshot).</summary>
    public ICollection<MenuOrderItemOption> Options { get; private set; } =
        new List<MenuOrderItemOption>();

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

/// <summary>
/// Adicional escolhido numa linha do pedido, congelado no ato:
/// snapshot de grupo, opção e delta (editar/excluir a opção no
/// cardápio depois não reescreve a comanda). O preço unitário da
/// linha já inclui a soma dos deltas. <see cref="MenuItemOptionId"/>
/// é denormalizado sem FK, só para rastrear de qual opção veio.
/// </summary>
public class MenuOrderItemOption
{
    public const int MaxGroupNameLength = MenuItemOptionGroup.MaxNameLength;
    public const int MaxOptionNameLength = MenuItemOption.MaxNameLength;

    private MenuOrderItemOption() { } // EF Core

    private MenuOrderItemOption(Guid menuOrderItemId, Guid menuItemOptionId,
        string groupName, string optionName, decimal priceDelta)
    {
        Id = Guid.NewGuid();
        MenuOrderItemId = menuOrderItemId;
        MenuItemOptionId = menuItemOptionId;
        GroupName = groupName;
        OptionName = optionName;
        PriceDelta = priceDelta;
    }

    public Guid Id { get; private set; }
    public Guid MenuOrderItemId { get; private set; }
    /// <summary>Opção do cardápio no ato do pedido (denormalizado, sem FK).</summary>
    public Guid MenuItemOptionId { get; private set; }
    /// <summary>Snapshot do nome do grupo ("Tamanho", "Adicionais").</summary>
    public string GroupName { get; private set; } = string.Empty;
    /// <summary>Snapshot do nome da opção ("G", "Bacon").</summary>
    public string OptionName { get; private set; } = string.Empty;
    /// <summary>Snapshot do delta que somou ao preço unitário.</summary>
    public decimal PriceDelta { get; private set; }

    public MenuOrderItem? MenuOrderItem { get; private set; }

    public static MenuOrderItemOption Create(Guid menuOrderItemId,
        Guid menuItemOptionId, string groupName, string optionName,
        decimal priceDelta)
    {
        if (menuOrderItemId == Guid.Empty)
            throw new DomainException("Linha do pedido é obrigatória.");
        var trimmedGroup = groupName?.Trim() ?? string.Empty;
        var trimmedOption = optionName?.Trim() ?? string.Empty;
        if (trimmedGroup.Length == 0
            || trimmedGroup.Length > MaxGroupNameLength
            || trimmedOption.Length == 0
            || trimmedOption.Length > MaxOptionNameLength)
            throw new DomainException("Adicional do pedido inválido.");
        if (priceDelta < 0)
            throw new DomainException("Adicional do pedido inválido.");
        return new MenuOrderItemOption(menuOrderItemId, menuItemOptionId,
            trimmedGroup, trimmedOption, priceDelta);
    }
}

/// <summary>
/// Parte da divisão da conta de um pedido: valor fechado em centavos
/// (as partes somam o total exato, resto nos primeiros), situação do
/// pagamento própria e, quando o Pix está configurado, copia-e-cola
/// próprio com snapshot de chave/nome/cidade e txid único da parte.
/// Sem Pix configurado, a parte é só o cálculo (pixPayload null na
/// API) e o acerto é no local, confirmado pelo dono.
/// Recriar a divisão substitui as partes ainda não pagas; parte
/// avisada/paga trava a recriação (regra da Application).
/// </summary>
public class MenuOrderSplitPart
{
    private MenuOrderSplitPart() { } // EF Core

    private MenuOrderSplitPart(Guid menuOrderId, int index, decimal amount,
        DateTime nowUtc)
    {
        Id = Guid.NewGuid();
        MenuOrderId = menuOrderId;
        Index = index;
        Amount = amount;
        PaymentStatus = MenuOrderPaymentStatuses.Unpaid;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid MenuOrderId { get; private set; }
    /// <summary>Posição da parte, começando em 1 ("parte 1 de 3").</summary>
    public int Index { get; private set; }
    /// <summary>Valor da parte (centavos exatos; soma das partes = total).</summary>
    public decimal Amount { get; private set; }
    /// <summary>unpaid | awaitingConfirmation | paid (ver MenuOrderPaymentStatuses).</summary>
    public string PaymentStatus { get; private set; } =
        MenuOrderPaymentStatuses.Unpaid;
    /// <summary>Snapshot da chave Pix da parte; null = parte sem Pix.</summary>
    public string? PixKey { get; private set; }
    public string? PixReceiverName { get; private set; }
    public string? PixReceiverCity { get; private set; }
    /// <summary>Txid único do Pix desta parte.</summary>
    public string? PixTxId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public MenuOrder? MenuOrder { get; private set; }

    /// <summary>Tem copia-e-cola Pix próprio?</summary>
    public bool HasPix => PixKey is not null && PixTxId is not null;

    public static MenuOrderSplitPart Create(Guid menuOrderId, int index,
        decimal amount, DateTime nowUtc)
    {
        if (menuOrderId == Guid.Empty)
            throw new DomainException("Pedido é obrigatório.");
        if (index < 1)
            throw new DomainException("Parte da divisão inválida.");
        if (amount <= 0)
            throw new DomainException(
                "O valor de cada parte da divisão deve ser maior que zero.");
        return new MenuOrderSplitPart(menuOrderId, index, amount,
            DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
    }

    /// <summary>Congela o Pix próprio da parte (snapshot, como o do pedido).</summary>
    public void SetPix(string pixKey, string pixReceiverName,
        string pixReceiverCity, string pixTxId, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(pixKey)
            || string.IsNullOrWhiteSpace(pixReceiverName)
            || string.IsNullOrWhiteSpace(pixReceiverCity))
            throw new DomainException("Dados do Pix da parte incompletos.");
        MenuOrder.ValidateTxId(pixTxId);
        PixKey = pixKey.Trim();
        PixReceiverName = pixReceiverName.Trim();
        PixReceiverCity = pixReceiverCity.Trim();
        PixTxId = pixTxId.Trim();
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Cliente avisou que pagou o Pix desta parte.</summary>
    public void ClaimPixPaid(DateTime nowUtc)
    {
        if (!HasPix)
            throw new DomainException(
                "Esta parte não tem Pix: o acerto é no local, com o atendente.");
        if (PaymentStatus != MenuOrderPaymentStatuses.Unpaid)
            throw new DomainException(PaymentStatus
                == MenuOrderPaymentStatuses.AwaitingConfirmation
                ? "Você já avisou o pagamento desta parte. Aguarde o " +
                  "local confirmar."
                : "Esta parte já está marcada como paga.");
        PaymentStatus = MenuOrderPaymentStatuses.AwaitingConfirmation;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Dono confirma o recebimento desta parte.</summary>
    public void ConfirmPayment(DateTime nowUtc)
    {
        if (PaymentStatus is not (MenuOrderPaymentStatuses.Unpaid
                or MenuOrderPaymentStatuses.AwaitingConfirmation))
            throw new DomainException("Esta parte já está marcada como paga.");
        PaymentStatus = MenuOrderPaymentStatuses.Paid;
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }
}
