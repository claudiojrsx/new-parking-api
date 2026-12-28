namespace Parking.Domain.Entities;

/// <summary>
/// Aprovação do local pela administração da Maré. Local novo nasce
/// <see cref="Pending"/> (invisível no público) e só entra no ar quando
/// um administrador aprova; recusado pode ser corrigido e reenviado pelo
/// dono; suspenso sai do público e só a administração reativa. Gravado
/// como texto com os códigos da API ("pending"/"approved"/"rejected"/
/// "suspended"); registros anteriores à aprovação nascem "approved" pelo
/// default da coluna (grandfather: quem já estava no ar continua).
/// </summary>
public enum PlaceApprovalStatus
{
    // Approved = 0 de propósito: é o valor padrão do CLR e o default da
    // coluna (grandfather dos registros antigos). Se Pending fosse 0, o
    // EF Core gravaria o default do banco ("approved") em local novo em
    // vez de "pending" — local novo define Pending explicitamente no
    // construtor da entidade.
    Approved = 0,
    Pending = 1,
    Rejected = 2,
    Suspended = 3,
}
