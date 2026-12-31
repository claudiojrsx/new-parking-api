using System.Net;
using System.Text.Json;
using Parking.Application.Common;
using Parking.Domain.Exceptions;

namespace Parking.Api.Middleware;

/// <summary>Traduz exceções conhecidas para respostas HTTP com JSON simples: { "error": "..." }.</summary>
public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            var (statusCode, message) = exception switch
            {
                NotFoundException => (HttpStatusCode.NotFound, exception.Message),
                ConflictException => (HttpStatusCode.Conflict, exception.Message),
                InvalidCredentialsException => (HttpStatusCode.Unauthorized, exception.Message),
                ForbiddenException => (HttpStatusCode.Forbidden, exception.Message),
                ServiceUnavailableException => (HttpStatusCode.ServiceUnavailable, exception.Message),
                BadGatewayException => (HttpStatusCode.BadGateway, exception.Message),
                ValidationException => (HttpStatusCode.BadRequest, exception.Message),
                // Ex.: upload acima do limite de tamanho do corpo da requisição.
                BadHttpRequestException => (HttpStatusCode.BadRequest,
                    "A foto deve ter no máximo 5 MB."),
                DomainException => (HttpStatusCode.BadRequest, exception.Message),
                _ => (HttpStatusCode.InternalServerError, "Erro interno. Tente novamente.")
            };

            if (statusCode == HttpStatusCode.InternalServerError)
                logger.LogError(exception, "Erro não tratado");

            context.Response.StatusCode = (int)statusCode;
            context.Response.ContentType = "application/json";
            // Exclusão de conta com locais: além do erro, quantos locais
            // seriam apagados, para o front pedir a confirmação certa.
            var body = exception is DeleteAccountPlacesConflictException placesConflict
                ? JsonSerializer.Serialize(new
                {
                    error = message,
                    placesCount = placesConflict.PlacesCount,
                })
                : JsonSerializer.Serialize(new { error = message });
            await context.Response.WriteAsync(body);
        }
    }
}
