using System.Security.Cryptography;
using System.Text;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

public class AuthService(
    IUserRepository users,
    IPasswordResetTokenRepository resetTokens,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService,
    IEmailSender emailSender,
    AppOptions appOptions,
    AdminOptions adminOptions,
    NotificationService notificationService,
    TimeProvider timeProvider,
    GoogleAuthOptions googleAuthOptions,
    IGoogleIdentityVerifier googleVerifier)
{
    /// <summary>Validade do link de redefinição.</summary>
    public static readonly TimeSpan ResetTokenLifetime = TimeSpan.FromHours(1);

    // Rate limit simples do forgot-password: no máximo 3 tokens gerados por
    // conta a cada 15 minutos. Acima disso, a resposta continua o mesmo 200
    // genérico — só não gera token novo (e não invalida o que já existe).
    private const int MaxResetRequestsPerWindow = 3;
    private static readonly TimeSpan ResetRequestWindow = TimeSpan.FromMinutes(15);

    private const string ForgotPasswordMessage =
        "Se houver uma conta com esse e-mail, você receberá um link para redefinir a senha.";

    private const string InvalidResetTokenMessage =
        "Este link de redefinição é inválido ou expirou. Solicite um novo link.";

    /// <summary>
    /// Cria a conta. Visitante (accountType omitido ou "visitor") nasce
    /// sem aprovação nenhuma, como sempre. Dono (accountType "owner")
    /// exige os dados do estabelecimento (ownerRequest) e nasce
    /// "pending": só cadastra locais depois que a administração aprovar a
    /// solicitação. OwnerRequest inválido/ausente é 400 e a conta NÃO é
    /// criada (validação antes de qualquer gravação).
    /// </summary>
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var (wantsOwner, ownerRequest) = ParseAccountType(
            request.AccountType, request.OwnerRequest);

        var email = request.Email.Trim().ToLowerInvariant();

        if (await users.GetByEmailAsync(email, cancellationToken) is not null)
            throw new ConflictException("Já existe uma conta com este e-mail.");

        var user = User.Create(request.Name, email, passwordHasher.Hash(request.Password));
        if (wantsOwner)
            user.RequestOwnerAccess(ownerRequest.EstablishmentName,
                ownerRequest.PlaceType, ownerRequest.City, ownerRequest.Phone,
                timeProvider.GetUtcNow().UtcDateTime);
        await users.AddAsync(user, cancellationToken);
        await users.SaveChangesAsync(cancellationToken);

        // Central de alertas: solicitação de dono nova avisa a
        // administração na hora (depois do commit do cadastro; aviso
        // nunca desfaz a conta criada). Visitante não gera nada.
        if (wantsOwner)
            await notificationService.NotifyAdminsOwnerRequestAsync(
                user, cancellationToken);

        return BuildResponse(user);
    }

    public GoogleAuthConfigResponse GoogleConfig() => new(
        googleAuthOptions.IsConfigured,
        googleAuthOptions.IsConfigured ? googleAuthOptions.ClientId.Trim() : null);

    /// <summary>
    /// Entra ou cria conta com Google. Conta já vinculada pelo subject
    /// entra direto; e-mail verificado igual ao de conta existente
    /// vincula nela (mesma pessoa, sem duplicar); senão cria visitante
    /// (ou dono pending, se accountType owner + ownerRequest, igual ao
    /// cadastro por senha). Conta nova ganha hash de senha aleatória
    /// inutilizável — login por senha só depois de "esqueci minha senha".
    /// </summary>
    public async Task<AuthResponse> GoogleLoginAsync(GoogleLoginRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!googleAuthOptions.IsConfigured)
            throw new ValidationException(
                "O login com Google ainda não está ativado na Maré. Entre com e-mail e senha.");
        var identity = await googleVerifier.VerifyAsync(request.IdToken, cancellationToken)
            ?? throw new InvalidCredentialsException(
                "Não foi possível confirmar sua conta Google. Tente de novo.");

        var user = await users.GetByGoogleSubjectAsync(identity.Subject, cancellationToken);
        var isNew = false;
        if (user is null)
        {
            user = await users.GetByEmailAsync(identity.Email, cancellationToken);
            if (user is not null && user.GoogleSubject is not null
                && user.GoogleSubject != identity.Subject)
                throw new ConflictException(
                    "Este e-mail já está vinculado a outra conta Google.");
            if (user is null)
            {
                var (wantsOwner, ownerRequest) = ParseAccountType(
                    request.AccountType, request.OwnerRequest);
                user = User.Create(identity.Name, identity.Email,
                    passwordHasher.Hash(GenerateRawToken() + GenerateRawToken()));
                if (wantsOwner)
                    user.RequestOwnerAccess(ownerRequest.EstablishmentName,
                        ownerRequest.PlaceType, ownerRequest.City, ownerRequest.Phone,
                        timeProvider.GetUtcNow().UtcDateTime);
                isNew = true;
            }
            user.LinkGoogle(identity.Subject);
            if (user.AvatarUrl is null && identity.PictureUrl is not null)
                user.SetAvatar(identity.PictureUrl);
            if (isNew) await users.AddAsync(user, cancellationToken);
            await users.SaveChangesAsync(cancellationToken);
            if (isNew && user.OwnerAccessStatus == OwnerAccessStatus.Pending)
                await notificationService.NotifyAdminsOwnerRequestAsync(user, cancellationToken);
        }
        if (user.IsBlocked)
            throw new ForbiddenException(
                "Sua conta foi bloqueada pela administração da Maré. " +
                "Se você acha que foi um engano, fale com a equipe da Maré.");
        return BuildResponse(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await users.GetByEmailAsync(email, cancellationToken);

        // Mesma mensagem para e-mail inexistente e senha errada (não vaza qual dos dois falhou).
        if (user is null || !passwordHasher.Verify(request.Password, user.PasswordHash))
            throw new InvalidCredentialsException("E-mail ou senha inválidos.");

        // Conta bloqueada pela administração não entra (só depois de
        // conferir a senha, para não vazar o bloqueio a quem chuta e-mail).
        if (user.IsBlocked)
            throw new ForbiddenException(
                "Sua conta foi bloqueada pela administração da Maré. " +
                "Se você acha que foi um engano, fale com a equipe da Maré.");

        return BuildResponse(user);
    }

    /// <summary>
    /// "Esqueci minha senha": sempre responde a mesma mensagem genérica,
    /// exista ou não a conta — sem enumeração de usuários. Se a conta
    /// existir (e não estiver no limite de pedidos), gera um token novo
    /// (invalidando os anteriores), guarda só o hash e envia o link.
    /// </summary>
    public async Task<MessageResponse> ForgotPasswordAsync(ForgotPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await users.GetByEmailAsync(email, cancellationToken);

        if (user is not null)
        {
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var recentRequests = await resetTokens.CountCreatedByUserSinceAsync(
                user.Id, now - ResetRequestWindow, cancellationToken);

            if (recentRequests < MaxResetRequestsPerWindow)
            {
                // Um link válido por vez: o pedido novo aposenta os anteriores.
                foreach (var pending in await resetTokens.ListPendingByUserAsync(user.Id, cancellationToken))
                    pending.Invalidate(now);

                var rawToken = GenerateRawToken();
                var token = PasswordResetToken.Create(
                    user.Id, HashToken(rawToken), now, now + ResetTokenLifetime);
                await resetTokens.AddAsync(token, cancellationToken);
                await resetTokens.SaveChangesAsync(cancellationToken);

                var resetLink =
                    $"{appOptions.FrontendUrl.TrimEnd('/')}/redefinir-senha?token={rawToken}";
                await emailSender.SendPasswordResetAsync(
                    user.Email, user.Name, resetLink, cancellationToken);
            }
        }

        return new MessageResponse(ForgotPasswordMessage);
    }

    /// <summary>
    /// Redefine a senha a partir do token do link. Token inexistente, usado,
    /// invalidado ou expirado retornam o mesmo erro genérico, sem distinguir
    /// o motivo. Não loga automaticamente: o dono entra com a senha nova.
    /// </summary>
    public async Task<MessageResponse> ResetPasswordAsync(ResetPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var token = await resetTokens.GetByTokenHashAsync(
            HashToken(request.Token.Trim()), cancellationToken);

        if (token?.User is null || !token.IsUsable(now))
            throw new ValidationException(InvalidResetTokenMessage);

        // Mesma política do cadastro (os DataAnnotations do DTO já barram,
        // mas o serviço não depende só deles). Conferido antes de consumir
        // o token: senha recusada não queima o link.
        if (request.NewPassword.Length is < 8 or > 100)
            throw new ValidationException("A senha precisa ter entre 8 e 100 caracteres.");

        token.User.ChangePassword(passwordHasher.Hash(request.NewPassword));
        token.MarkUsed(now);

        // Qualquer outro link pendente da conta morre junto com a troca.
        foreach (var pending in await resetTokens.ListPendingByUserAsync(token.UserId, cancellationToken))
            pending.Invalidate(now);

        await resetTokens.SaveChangesAsync(cancellationToken);

        return new MessageResponse(
            "Senha redefinida com sucesso. Entre com a sua nova senha.");
    }

    private static (bool WantsOwner, (string EstablishmentName, PlaceType PlaceType, string City, string Phone) OwnerRequest)
        ParseAccountType(string? accountTypeRaw, OwnerRequestRequest? ownerRequestRaw)
    {
        var accountType = accountTypeRaw?.Trim().ToLowerInvariant();
        var wantsOwner = accountType switch
        {
            null or "" or "visitor" => false,
            "owner" => true,
            _ => throw new ValidationException(
                $"Tipo de conta inválido: \"{accountTypeRaw?.Trim()}\". " +
                "Valores válidos: \"visitor\" (visitante) ou \"owner\" " +
                "(dono de estabelecimento)."),
        };
        var ownerRequest = wantsOwner
            ? OwnerAccess.ValidateRequest(ownerRequestRaw,
                "Para criar uma conta de dono, informe os dados do " +
                "estabelecimento (nome, tipo, cidade e telefone).")
            : default;
        return (wantsOwner, ownerRequest);
    }

    private AuthResponse BuildResponse(User user)
    {
        var (token, expiresAt) = jwtTokenService.GenerateToken(user);
        // Mesmo plano efetivo/recursos do perfil (GET /me), para o
        // front já saber os cadeados no login.
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var (plan, planExpiresAtUtc) =
            PlanAccess.ProfilePlan(user, adminOptions, now);
        return new AuthResponse(token, expiresAt, new UserResponse(
            user.Id, user.Name, user.Email, adminOptions.IsAdmin(user.Email),
            OwnerAccess.StatusCode(user.OwnerAccessStatus),
            OwnerAccess.CanCreatePlaces(user, adminOptions),
            OwnerAccess.ToResponse(user),
            plan, planExpiresAtUtc,
            PlanAccess.Features(user, adminOptions, now),
            user.AvatarUrl));
    }

    /// <summary>32 bytes de aleatoriedade criptográfica em base64url (43 caracteres).</summary>
    internal static string GenerateRawToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    /// <summary>SHA-256 em hex minúsculo — é só isso que vai para o banco.</summary>
    internal static string HashToken(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)))
            .ToLowerInvariant();
}
