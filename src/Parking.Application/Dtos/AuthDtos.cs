using System.ComponentModel.DataAnnotations;

namespace Parking.Application.Dtos;

/// <summary>
/// Cadastro de conta. <paramref name="AccountType"/> omitido/null ou
/// "visitor" cria conta de visitante (sem aprovação nenhuma, como sempre);
/// "owner" cria a conta já pedindo acesso de dono de estabelecimento —
/// nesse caso <paramref name="OwnerRequest"/> é obrigatório e validado
/// (inválido/ausente é 400 { error } e a conta NÃO é criada) e a conta
/// nasce "pending", aguardando a administração aprovar antes de poder
/// cadastrar locais. A conta é única: visitante pode pedir para virar
/// dono depois, em POST /me/owner-request.
/// </summary>
public record RegisterRequest(
    [Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, EmailAddress, StringLength(180)] string Email,
    [Required, StringLength(100, MinimumLength = 8)] string Password,
    string? AccountType = null,
    OwnerRequestRequest? OwnerRequest = null);

/// <summary>Login/cadastro com Google: ID token do Google Identity Services.
/// accountType/ownerRequest têm o mesmo sentido do cadastro por senha e só
/// são usados quando a conta ainda não existe.</summary>
public record GoogleLoginRequest(
    [Required, StringLength(4096)] string IdToken,
    string? AccountType = null,
    OwnerRequestRequest? OwnerRequest = null);

public record GoogleAuthConfigResponse(bool Enabled, string? ClientId);

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

/// <summary>Pedido de recuperação de senha. A resposta é sempre a mesma
/// mensagem genérica, exista ou não a conta (sem enumeração de usuários).</summary>
public record ForgotPasswordRequest(
    [Required, EmailAddress, StringLength(180)] string Email);

/// <summary>Redefinição com o token do link. A nova senha segue a mesma
/// política do cadastro (8 a 100 caracteres).</summary>
public record ResetPasswordRequest(
    [Required] string Token,
    [Required, StringLength(100, MinimumLength = 8)] string NewPassword);

/// <summary>Resposta simples dos fluxos de recuperação de senha.</summary>
public record MessageResponse(string Message);

/// <summary>
/// Usuário no login/cadastro; IsAdmin = e-mail na lista Admin:Emails do
/// servidor. OwnerAccessStatus é "none" (visitante), "pending",
/// "approved" ou "rejected"; CanCreatePlaces é true quando approved ou
/// administrador; OwnerRequest é a última solicitação de dono (null se
/// nunca pediu). Plan/PlanExpiresAtUtc/PlanFeatures são os mesmos do
/// perfil (GET /me): código efetivo do plano, validade gravada e
/// recursos liberados — para o front já saber os cadeados no login,
/// sem esperar o /me. AvatarUrl é a foto de perfil (POST /me/avatar);
/// null = sem foto.
/// </summary>
public record UserResponse(
    Guid Id,
    string Name,
    string Email,
    bool IsAdmin = false,
    string OwnerAccessStatus = "none",
    bool CanCreatePlaces = false,
    OwnerRequestResponse? OwnerRequest = null,
    string Plan = "essential",
    DateTime? PlanExpiresAtUtc = null,
    PlanFeaturesResponse? PlanFeatures = null,
    string? AvatarUrl = null);

public record AuthResponse(string Token, DateTime ExpiresAt, UserResponse User);
