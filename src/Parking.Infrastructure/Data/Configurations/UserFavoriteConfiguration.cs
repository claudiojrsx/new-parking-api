using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class UserFavoriteConfiguration : IEntityTypeConfiguration<UserFavorite>
{
    public void Configure(EntityTypeBuilder<UserFavorite> builder)
    {
        builder.ToTable("UserFavorites");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.CreatedAt).IsRequired();

        // Um favorito por conta por local (merge/PUT idempotentes).
        builder.HasIndex(f => new { f.UserId, f.ParkingLotId }).IsUnique();
        // Favoritos de um local (limpeza quando o local é apagado de vez).
        builder.HasIndex(f => f.ParkingLotId);

        // Excluir a conta apaga os favoritos dela.
        builder.HasOne(f => f.User)
            .WithMany()
            .HasForeignKey(f => f.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        // Excluir o local de vez (só na exclusão de conta do dono; o
        // DELETE comum é lógico) apaga os favoritos apontando para ele.
        // Sem multiple cascade paths: User -> ParkingLot é Restrict, então
        // o único caminho em cascata até aqui a partir da conta é o direto.
        builder.HasOne(f => f.ParkingLot)
            .WithMany()
            .HasForeignKey(f => f.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
