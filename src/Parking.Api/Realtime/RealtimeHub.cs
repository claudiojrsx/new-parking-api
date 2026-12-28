using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Parking.Application.Interfaces;

namespace Parking.Api.Realtime;

/// <summary>
/// Grupo privado de cada conta no hub: "user:{userId}". É o único grupo
/// que existe — cada conexão entra só no grupo da própria conta e toda
/// emissão é endereçada a um grupo desses, então nenhum cliente recebe
/// evento de outra conta. Hub e emissor compartilham esta função para o
/// nome nunca divergir entre quem entra e quem empurra.
/// </summary>
public static class RealtimeGroups
{
    public static string ForUser(Guid userId) => $"user:{userId}";
}

/// <summary>
/// Hub de tempo real da Maré (/hubs/realtime). Só empurra: não há
/// nenhum método invocável pelo cliente — o front conecta, escuta
/// notificationCreated / reservationChanged / pointsChanged (ver
/// RealtimeEvents na Application) e recarrega os dados pelas rotas REST
/// de sempre. Nada aqui expõe dado de outra conta.
///
/// Autenticação: o mesmo JWT das rotas REST. Navegador não manda header
/// Authorization no WebSocket, então o cliente SignalR usa
/// accessTokenFactory e o token chega na query string (access_token) —
/// aceito SOMENTE neste caminho (ver OnMessageReceived no Program.cs;
/// nas rotas REST, token em query continua valendo nada).
///
/// Ao conectar, a conta é relida do banco (mesmo padrão das rotas
/// autenticadas, onde o middleware barra conta bloqueada): conta
/// bloqueada ou já excluída não fica conectada — a conexão é abortada
/// antes de entrar no grupo, mesmo com JWT ainda válido.
/// </summary>
[Authorize]
public class RealtimeHub(
    IUserRepository users,
    ILogger<RealtimeHub> logger) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var sub = Context.User?.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(sub, out var userId))
        {
            // [Authorize] já barra anônimo/token inválido no negotiate;
            // isto é só a rede de segurança para um sub ilegível.
            Context.Abort();
            return;
        }

        try
        {
            var user = await users.GetByIdAsync(
                userId, Context.ConnectionAborted);
            if (user is null || user.IsBlocked)
            {
                // Conta excluída ou bloqueada depois que o token foi
                // emitido: não conecta (e não entra em grupo nenhum).
                Context.Abort();
                return;
            }
        }
        catch (Exception exception)
            when (!Context.ConnectionAborted.IsCancellationRequested)
        {
            // Sem confirmar a conta no banco, não conecta — melhor o
            // front reconectar depois do que uma conexão sem dono.
            // Log sem token nem dado pessoal: só o id da conta.
            logger.LogWarning(exception,
                "Tempo real: falha ao conferir a conta {UserId} na " +
                "conexão; conexão abortada.", userId);
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(
            Context.ConnectionId, RealtimeGroups.ForUser(userId),
            Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }
}
