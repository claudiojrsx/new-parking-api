namespace Parking.Domain.Entities;

/// <summary>
/// Acesso de dono de estabelecimento da conta. A conta é única: visitante
/// nasce <see cref="None"/> (sem aprovação nenhuma para usar a plataforma)
/// e só passa pela validação da administração quando pede para virar dono
/// — no cadastro (accountType "owner") ou depois, pela área da conta
/// (POST /me/owner-request). <see cref="Pending"/> aguarda análise,
/// <see cref="Approved"/> pode cadastrar locais e <see cref="Rejected"/>
/// pode corrigir e reenviar. Gravado como texto com os códigos da API
/// ("none"/"pending"/"approved"/"rejected"); contas anteriores a esta
/// etapa nascem "none" pelo default da coluna e quem já tinha local é
/// marcado "approved" pela migration (grandfather). Administrador
/// (Admin:Emails no servidor) pode cadastrar locais independente do
/// status — isso é regra da Application, não deste enum.
/// </summary>
public enum OwnerAccessStatus
{
    // None = 0 de propósito: é o valor padrão do CLR e o default da
    // coluna. Conta de visitante nasce None sem definir nada; dono novo
    // define Pending explicitamente (RequestOwnerAccess no User).
    None = 0,
    Pending = 1,
    Approved = 2,
    Rejected = 3,
}
