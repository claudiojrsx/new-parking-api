using System.ComponentModel.DataAnnotations;

namespace Parking.Application.Dtos;

public record RegisterRequest(
    [Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, EmailAddress, StringLength(180)] string Email,
    [Required, StringLength(100, MinimumLength = 8)] string Password);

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

public record UserResponse(Guid Id, string Name, string Email);

public record AuthResponse(string Token, DateTime ExpiresAt, UserResponse User);
