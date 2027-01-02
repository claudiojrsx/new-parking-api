using Microsoft.AspNetCore.Mvc;
using Parking.Application.Dtos;
using Parking.Application.Services;

namespace Parking.Api.Controllers;

[ApiController]
[Route("auth")]
public class AuthController(AuthService authService) : ControllerBase
{
    /// <summary>
    /// Cria a conta e já retorna o token JWT. accountType omitido ou
    /// "visitor" = visitante (sem aprovação); "owner" exige ownerRequest
    /// { establishmentName, placeType, city, phone } e nasce "pending",
    /// aguardando a administração aprovar o acesso de dono (inválido é
    /// 400 { error } e a conta não é criada).
    /// </summary>
    [HttpPost("register")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var response = await authService.RegisterAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, response);
    }

    /// <summary>Login com Google ligado? ClientId é público (vai no
    /// navegador); vazio/desligado = front esconde o botão.</summary>
    [HttpGet("google/config")]
    public ActionResult<GoogleAuthConfigResponse> GoogleConfig() =>
        Ok(authService.GoogleConfig());

    /// <summary>Entra ou cria conta com o ID token do Google.</summary>
    [HttpPost("google")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Google(
        GoogleLoginRequest request, CancellationToken cancellationToken) =>
        Ok(await authService.GoogleLoginAsync(request, cancellationToken));

    /// <summary>Autentica e retorna o token JWT.</summary>
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken cancellationToken) =>
        Ok(await authService.LoginAsync(request, cancellationToken));

    /// <summary>
    /// "Esqueci minha senha": envia o link de redefinição (válido por 1 hora).
    /// Responde sempre 200 com a mesma mensagem genérica, exista ou não a
    /// conta — sem enumeração de usuários. Sem SMTP em Development, o link
    /// é impresso no console da API.
    /// </summary>
    [HttpPost("forgot-password")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MessageResponse>> ForgotPassword(
        ForgotPasswordRequest request, CancellationToken cancellationToken) =>
        Ok(await authService.ForgotPasswordAsync(request, cancellationToken));

    /// <summary>
    /// Redefine a senha com o token do link (uso único). Token inválido,
    /// expirado ou já usado retorna 400 com erro genérico. Não loga
    /// automaticamente: entre com a nova senha.
    /// </summary>
    [HttpPost("reset-password")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MessageResponse>> ResetPassword(
        ResetPasswordRequest request, CancellationToken cancellationToken) =>
        Ok(await authService.ResetPasswordAsync(request, cancellationToken));
}
