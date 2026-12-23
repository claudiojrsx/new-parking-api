namespace Parking.Domain.Exceptions;

/// <summary>Erro de regra de negócio do domínio (vira HTTP 400 na API).</summary>
public class DomainException(string message) : Exception(message);
