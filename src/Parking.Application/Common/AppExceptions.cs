namespace Parking.Application.Common;

/// <summary>Recurso não encontrado (ou não pertence ao usuário). Vira HTTP 404.</summary>
public class NotFoundException(string message) : Exception(message);

/// <summary>Conflito, ex.: e-mail já cadastrado. Vira HTTP 409.</summary>
public class ConflictException(string message) : Exception(message);

/// <summary>Credenciais inválidas. Vira HTTP 401.</summary>
public class InvalidCredentialsException(string message) : Exception(message);

/// <summary>Parâmetro de entrada inválido (ex.: latitude sem longitude). Vira HTTP 400.</summary>
public class ValidationException(string message) : Exception(message);
