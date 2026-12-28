namespace Parking.Application.Common;

/// <summary>Recurso não encontrado (ou não pertence ao usuário). Vira HTTP 404.</summary>
public class NotFoundException(string message) : Exception(message);

/// <summary>Conflito, ex.: e-mail já cadastrado. Vira HTTP 409.</summary>
public class ConflictException(string message) : Exception(message);

/// <summary>Credenciais inválidas. Vira HTTP 401.</summary>
public class InvalidCredentialsException(string message) : Exception(message);

/// <summary>Parâmetro de entrada inválido (ex.: latitude sem longitude). Vira HTTP 400.</summary>
public class ValidationException(string message) : Exception(message);

/// <summary>
/// Exclusão de conta barrada porque a conta tem locais e a confirmação de
/// apagar os locais junto não veio. Vira HTTP 409 com
/// <c>{ "error": "...", "placesCount": N }</c> — o front mostra quantos
/// locais seriam apagados e pede a confirmação explícita.
/// </summary>
public class DeleteAccountPlacesConflictException(string message, int placesCount)
    : ConflictException(message)
{
    public int PlacesCount { get; } = placesCount;
}

/// <summary>Autenticado, mas sem permissão (ex.: /admin-api sem ser admin). Vira HTTP 403.</summary>
public class ForbiddenException(string message) : Exception(message);
