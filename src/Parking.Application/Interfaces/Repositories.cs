using Parking.Domain.Entities;

namespace Parking.Application.Interfaces;

public interface IUserRepository
{
    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);
    Task AddAsync(User user, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IPasswordResetTokenRepository
{
    /// <summary>Token pelo hash (com o usuário dono); null se não existir.</summary>
    Task<PasswordResetToken?> GetByTokenHashAsync(string tokenHash,
        CancellationToken cancellationToken = default);

    /// <summary>Tokens do usuário ainda não usados nem invalidados.</summary>
    Task<IReadOnlyList<PasswordResetToken>> ListPendingByUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Quantos tokens foram criados para o usuário desde o instante dado (rate limit).</summary>
    Task<int> CountCreatedByUserSinceAsync(Guid userId, DateTime sinceUtc,
        CancellationToken cancellationToken = default);

    Task AddAsync(PasswordResetToken token, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IParkingLotRepository
{
    /// <summary>Estacionamentos ativos do dono, com preços e disponibilidade.</summary>
    Task<IReadOnlyList<ParkingLot>> ListByOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default);

    /// <summary>Busca com preços e disponibilidade (inclui inativos; quem chama decide).</summary>
    Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Estacionamentos ativos para a busca pública, com preços e disponibilidade (somente leitura).</summary>
    Task<IReadOnlyList<ParkingLot>> ListActiveAsync(bool onlyAvailable,
        CancellationToken cancellationToken = default);

    /// <summary>Estacionamento ativo por id para a busca pública (somente leitura); null se não existir ou estiver inativo.</summary>
    Task<ParkingLot?> GetActiveByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(ParkingLot parkingLot, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca horários novos como inserção. Necessário porque o OpeningHour
    /// já nasce com Id preenchido: adicionado só pela navegação de um
    /// ParkingLot já rastreado, o EF Core o trataria como existente
    /// (Modified) e geraria UPDATE em vez de INSERT.
    /// </summary>
    void AddOpeningHours(IEnumerable<OpeningHour> openingHours);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
