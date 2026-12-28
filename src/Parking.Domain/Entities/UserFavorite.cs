using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Local favoritado por uma conta (visitante ou dono — a conta é a mesma).
///
/// Favoritar continua funcionando sem login, guardado só no aparelho
/// (localStorage); esta tabela é a versão sincronizada de quem criou conta
/// na Maré: o favorito acompanha a pessoa entre aparelhos e a lista do
/// aparelho é fundida na conta no login (merge), sem duplicar — índice
/// único (<see cref="UserId"/>, <see cref="ParkingLotId"/>).
///
/// Local inativo pode continuar favoritado (o dono desativou depois, ou o
/// merge trouxe um id antigo): a linha fica, e quem monta os cards pelo
/// endpoint público by-ids simplesmente não recebe o local enquanto ele
/// estiver inativo. Local que não existe, aí sim, é recusado na escrita.
/// Excluir a conta ou excluir o local de vez apaga os favoritos em cascata.
/// </summary>
public class UserFavorite
{
    private UserFavorite() { } // EF Core

    private UserFavorite(Guid userId, Guid parkingLotId, DateTime createdAtUtc)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        ParkingLotId = parkingLotId;
        CreatedAt = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid ParkingLotId { get; private set; }
    /// <summary>Quando foi favoritado (UTC).</summary>
    public DateTime CreatedAt { get; private set; }

    public User? User { get; private set; }
    public ParkingLot? ParkingLot { get; private set; }

    public static UserFavorite Create(Guid userId, Guid parkingLotId, DateTime createdAtUtc)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Local é obrigatório.");

        // Precisão de microssegundo (a do timestamptz do Postgres): sem
        // isso, a data devolvida na criação (memória, 100ns) diferia da
        // lida do banco no PUT idempotente seguinte.
        var utc = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
        return new UserFavorite(userId, parkingLotId,
            utc.AddTicks(-(utc.Ticks % 10)));
    }
}
