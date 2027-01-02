namespace Parking.Domain.Entities;

/// <summary>
/// Conta da Maré: a mesma conta serve para o visitante (favoritos, cupons
/// e avaliações sincronizados) e para o dono de local (cadastro de
/// estacionamento/quiosque/bar). Conta é opcional para usar a plataforma —
/// buscar, favoritar no aparelho, pegar cupom e avaliar continuam sem
/// login; quem cria conta ganha a sincronização entre aparelhos (ver
/// UserFavorite e o UserId opcional de CouponClaim/Review).
///
/// Visitante não passa por aprovação nenhuma. Para cadastrar locais, a
/// conta precisa do acesso de dono aprovado pela administração
/// (<see cref="OwnerAccessStatus"/>): pede no cadastro
/// (accountType "owner") ou depois, pela área da conta, informando o
/// estabelecimento pretendido (campos OwnerRequest* abaixo — a última
/// solicitação fica gravada na própria conta, sem tabela separada).
/// </summary>
public class User
{
    private User() { } // EF Core

    private User(string name, string email, string passwordHash)
    {
        Id = Guid.NewGuid();
        Name = name;
        Email = email;
        PasswordHash = passwordHash;
        CreatedAt = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    /// Foto de perfil (avatar): URL pública da imagem enviada em
    /// POST /me/avatar (relativa /uploads/avatars/... no storage Local,
    /// absoluta do bucket no S3/R2 — mesmo padrão das fotos de local).
    /// Null = sem foto (o front mostra iniciais/placeholder). É pública
    /// por desenho: aparece nas avaliações da conta, para o dono nas
    /// reservas/comandas do cliente e na lista de usuários do admin;
    /// o e-mail continua nunca aparecendo em DTO público.
    /// </summary>
    public string? AvatarUrl { get; private set; }

    /// <summary>Subject (sub) da conta Google vinculada; null = só senha.</summary>
    public string? GoogleSubject { get; private set; }

    public void LinkGoogle(string subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
            throw new Exceptions.DomainException("Conta Google inválida.");
        GoogleSubject = subject.Trim();
    }

    /// <summary>Define/troca a foto de perfil (URL já salva no storage).</summary>
    public void SetAvatar(string avatarUrl)
    {
        if (string.IsNullOrWhiteSpace(avatarUrl))
            throw new Exceptions.DomainException("Foto de perfil é obrigatória.");
        AvatarUrl = avatarUrl.Trim();
    }

    /// <summary>Remove a foto de perfil (volta a null). Idempotente.</summary>
    public void ClearAvatar() => AvatarUrl = null;

    /// <summary>Bloqueada pela administração: não entra nem gerencia (token antigo é recusado).</summary>
    public bool IsBlocked { get; private set; }

    /// <summary>Quando foi bloqueada (UTC); null se nunca/ desbloqueada.</summary>
    public DateTime? BlockedAtUtc { get; private set; }

    public void Block(DateTime nowUtc)
    {
        IsBlocked = true;
        BlockedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    public void Unblock()
    {
        IsBlocked = false;
        BlockedAtUtc = null;
    }

    // ----- acesso de dono de estabelecimento -----

    /// <summary>
    /// Status do acesso de dono: none (visitante, nunca pediu), pending
    /// (aguardando análise), approved (pode cadastrar locais) ou rejected
    /// (recusado, pode reenviar). Ver <see cref="OwnerAccessStatus"/>.
    /// </summary>
    public OwnerAccessStatus OwnerAccessStatus { get; private set; } =
        OwnerAccessStatus.None;

    /// <summary>Nome do estabelecimento da última solicitação; null se nunca pediu.</summary>
    public string? OwnerRequestEstablishmentName { get; private set; }

    /// <summary>Tipo pretendido na última solicitação (código da API do tipo).</summary>
    public PlaceType? OwnerRequestPlaceType { get; private set; }

    /// <summary>Cidade do estabelecimento da última solicitação.</summary>
    public string? OwnerRequestCity { get; private set; }

    /// <summary>Telefone de contato da última solicitação.</summary>
    public string? OwnerRequestPhone { get; private set; }

    /// <summary>Motivo da recusa da última solicitação; null se não foi recusada.</summary>
    public string? OwnerRejectionReason { get; private set; }

    /// <summary>Quando a última solicitação foi enviada (UTC); null se nunca pediu.</summary>
    public DateTime? OwnerRequestedAtUtc { get; private set; }

    /// <summary>Quando a administração decidiu a última solicitação (UTC).</summary>
    public DateTime? OwnerReviewedAtUtc { get; private set; }

    // ----- plano da conta (gating de recursos do dono) -----

    /// <summary>
    /// Plano gravado da conta: essential (grátis, padrão), plus, pro
    /// ou multi. Ver <see cref="AccountPlan"/>. Quem atribui é a
    /// administração (PUT /admin-api/users/{id}/plan); não há
    /// pagamento online nesta etapa. O plano EFETIVO (com validade
    /// vencida caindo para essential e admin podendo tudo) é regra da
    /// Application (PlanAccess), não deste campo.
    /// </summary>
    public AccountPlan Plan { get; private set; } = AccountPlan.Essential;

    /// <summary>
    /// Validade do plano gravado (UTC); null = sem validade (não
    /// vence). Vencida, o plano efetivo volta a essential na hora de
    /// conferir recurso — sem apagar nem esconder o que já foi criado
    /// (grandfather: cupom antigo continua pegável/validável, evento
    /// existente continua público, reserva já feita continua
    /// gerenciável, câmera já publicada continua visível).
    /// </summary>
    public DateTime? PlanExpiresAtUtc { get; private set; }

    /// <summary>
    /// Administração atribui (ou troca) o plano da conta, com validade
    /// opcional. Validade no passado é aceita de propósito: o plano
    /// efetivo cai para essential de imediato (é um jeito de encerrar
    /// um plano pago sem apagar o registro do que foi atribuído).
    /// </summary>
    public void SetPlan(AccountPlan plan, DateTime? planExpiresAtUtc)
    {
        Plan = plan;
        PlanExpiresAtUtc = planExpiresAtUtc is { } expires
            ? DateTime.SpecifyKind(
                expires.Kind == DateTimeKind.Local
                    ? expires.ToUniversalTime()
                    : expires,
                DateTimeKind.Utc)
            : null;
    }

    /// <summary>
    /// Seed de demonstração: a conta demo fica no plano multi (sem
    /// validade), para os exemplos locais — cupons, recompensa de
    /// pontos, câmeras, reservas, agenda, métricas — funcionarem sem
    /// a trava de plano barrar a demonstração. Idempotente: rodar o
    /// seed de novo só garante o multi.
    /// </summary>
    public void SetPlanAsDemoSeed()
    {
        Plan = AccountPlan.Multi;
        PlanExpiresAtUtc = null;
    }

    // ----- preferências da central de alertas -----
    // Uma por categoria de aviso; todas nascem ligadas. Categoria
    // desligada NÃO gera aviso novo (a geração confere antes de criar);
    // avisos já gerados continuam na central até a retenção limpar.

    /// <summary>Avisos de cupons (novo em local favorito, vencendo).</summary>
    public bool NotifyCoupons { get; private set; } = true;

    /// <summary>Avisos de movimento/vagas (local tranquilo, vaga livre).</summary>
    public bool NotifyMovement { get; private set; } = true;

    /// <summary>Avisos de decisões da administração (dono/local).</summary>
    public bool NotifyDecisions { get; private set; } = true;

    /// <summary>Avisos de evento novo na agenda de local favorito.</summary>
    public bool NotifyEvents { get; private set; } = true;

    /// <summary>Avisos de pontos de fidelidade ganhos (pointsEarned).</summary>
    public bool NotifyPoints { get; private set; } = true;

    /// <summary>
    /// Avisos de reservas (pedido novo/cancelamento para o dono;
    /// confirmação/recusa/cancelamento para o visitante).
    /// </summary>
    public bool NotifyReservations { get; private set; } = true;

    /// <summary>
    /// Avisos de administração (solicitação de dono nova e local
    /// aguardando aprovação). Só gera para conta administradora
    /// (Admin:Emails no servidor); nas demais contas a preferência
    /// existe mas nunca dispara aviso.
    /// </summary>
    public bool NotifyAdmin { get; private set; } = true;

    public void SetNotificationPreferences(bool coupons, bool movement,
        bool decisions, bool events, bool points, bool reservations,
        bool admin)
    {
        NotifyCoupons = coupons;
        NotifyMovement = movement;
        NotifyDecisions = decisions;
        NotifyEvents = events;
        NotifyPoints = points;
        NotifyReservations = reservations;
        NotifyAdmin = admin;
    }

    // ----- pontos de fidelidade -----

    /// <summary>
    /// Saldo de pontos de fidelidade, materializado na conta e sempre
    /// igual à soma earn − spend do livro-razão (PointTransactions):
    /// crédito e débito mexem aqui e lançam no livro na mesma transação,
    /// com lock da linha do usuário (ver PointsService/CouponService) e
    /// check constraint de não-negativo no banco. Nunca fica negativo.
    /// </summary>
    public int PointsBalance { get; private set; }

    /// <summary>Credita pontos ganhos (cupom vinculado validado). Quem chama lança no livro.</summary>
    public void CreditPoints(int points)
    {
        if (points <= 0)
            throw new Exceptions.DomainException("Os pontos creditados devem ser positivos.");
        PointsBalance += points;
    }

    /// <summary>
    /// Debita o custo de uma recompensa. Saldo insuficiente é barrado
    /// aqui também (rede de segurança); a mensagem amigável com os
    /// números é montada pela Application antes, com o saldo travado.
    /// </summary>
    public void DebitPoints(int points)
    {
        if (points <= 0)
            throw new Exceptions.DomainException("Os pontos debitados devem ser positivos.");
        if (PointsBalance < points)
            throw new Exceptions.DomainException("Saldo de pontos insuficiente.");
        PointsBalance -= points;
    }

    /// <summary>
    /// Envia (ou reenvia, depois de recusa) a solicitação de acesso de
    /// dono: volta para pending, grava os dados do estabelecimento, limpa
    /// o motivo da recusa anterior e atualiza o carimbo do pedido. Quem
    /// pode pedir (none/rejected; pending/approved/admin não) é regra da
    /// Application, que também valida tamanhos antes de chamar.
    /// </summary>
    public void RequestOwnerAccess(string establishmentName, PlaceType placeType,
        string city, string phone, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(establishmentName))
            throw new Exceptions.DomainException(
                "Informe o nome do estabelecimento.");
        if (string.IsNullOrWhiteSpace(city))
            throw new Exceptions.DomainException("Informe a cidade do estabelecimento.");
        if (string.IsNullOrWhiteSpace(phone))
            throw new Exceptions.DomainException("Informe um telefone de contato.");

        OwnerAccessStatus = OwnerAccessStatus.Pending;
        OwnerRequestEstablishmentName = establishmentName.Trim();
        OwnerRequestPlaceType = placeType;
        OwnerRequestCity = city.Trim();
        OwnerRequestPhone = phone.Trim();
        OwnerRejectionReason = null;
        OwnerRequestedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
        OwnerReviewedAtUtc = null;
    }

    /// <summary>Administração aprova o acesso de dono: pode cadastrar locais.</summary>
    public void ApproveOwnerAccess(DateTime nowUtc)
    {
        OwnerAccessStatus = OwnerAccessStatus.Approved;
        OwnerRejectionReason = null;
        OwnerReviewedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>Administração recusa com motivo; a conta pode corrigir e reenviar.</summary>
    public void RejectOwnerAccess(string reason, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new Exceptions.DomainException("Informe o motivo da recusa.");
        OwnerAccessStatus = OwnerAccessStatus.Rejected;
        OwnerRejectionReason = reason.Trim();
        OwnerReviewedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Seed de demonstração: a conta demo nasce (e continua) aprovada como
    /// dona, para os locais de exemplo poderem ser gerenciados. Idempotente
    /// — rodar o seed de novo só garante o approved, sem duplicar nada.
    /// </summary>
    public void ApproveOwnerAccessAsDemoSeed()
    {
        if (OwnerAccessStatus == OwnerAccessStatus.Approved) return;
        OwnerAccessStatus = OwnerAccessStatus.Approved;
        OwnerRejectionReason = null;
        OwnerReviewedAtUtc ??= DateTime.UtcNow;
    }

    public ICollection<ParkingLot> ParkingLots { get; private set; } = new List<ParkingLot>();
    public ICollection<PasswordResetToken> PasswordResetTokens { get; private set; } =
        new List<PasswordResetToken>();

    /// <summary>Troca o nome de exibição (PATCH /me). E-mail não muda por aqui.</summary>
    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new Exceptions.DomainException("Nome é obrigatório.");

        Name = name.Trim();
    }

    /// <summary>Troca o hash da senha (fluxo "esqueci minha senha" e PATCH /me/change-password).</summary>
    public void ChangePassword(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new Exceptions.DomainException("Hash de senha é obrigatório.");

        PasswordHash = passwordHash;
    }

    public static User Create(string name, string email, string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new Exceptions.DomainException("Nome é obrigatório.");
        if (string.IsNullOrWhiteSpace(email))
            throw new Exceptions.DomainException("E-mail é obrigatório.");
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new Exceptions.DomainException("Hash de senha é obrigatório.");

        return new User(name.Trim(), email.Trim().ToLowerInvariant(), passwordHash);
    }
}
