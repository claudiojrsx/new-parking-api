using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

public class MenuItemConfiguration : IEntityTypeConfiguration<MenuItem>
{
    public void Configure(EntityTypeBuilder<MenuItem> builder)
    {
        builder.ToTable("MenuItems");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Name).HasMaxLength(MenuItem.MaxNameLength).IsRequired();
        builder.Property(i => i.Description).HasMaxLength(MenuItem.MaxDescriptionLength);
        // decimal(10,2)/numeric(10,2), como os demais preços; 0 = consultar.
        builder.Property(i => i.Price).HasPrecision(10, 2).IsRequired();
        builder.Property(i => i.IsAvailable).IsRequired();
        builder.Property(i => i.IsFeatured).IsRequired();
        builder.Property(i => i.SortOrder).IsRequired();
        // Duração do serviço (agenda do estúdio): itens existentes
        // nascem com o padrão 30 pelo default da coluna.
        builder.Property(i => i.DurationMinutes)
            .HasDefaultValue(MenuItem.DefaultDurationMinutes).IsRequired();
        // Estoque finito da comanda; null = ilimitado.
        builder.Property(i => i.StockQuantity);
        // IsSoldOut é calculado (disponibilidade + estoque), não coluna.
        builder.Ignore(i => i.IsSoldOut);
        builder.Property(i => i.PhotoUrl).HasMaxLength(500);
        builder.Property(i => i.CreatedAtUtc).IsRequired();
        builder.Property(i => i.UpdatedAtUtc).IsRequired();

        // Itens ordenados de uma categoria; contagem/teto por local pelo
        // ParkingLotId denormalizado, sem join pela categoria.
        builder.HasIndex(i => new { i.CategoryId, i.SortOrder });
        builder.HasIndex(i => i.ParkingLotId);

        // Excluir a categoria exclui os itens em cascata.
        builder.HasOne(i => i.Category)
            .WithMany(c => c.Items)
            .HasForeignKey(i => i.CategoryId)
            .OnDelete(DeleteBehavior.Cascade);

        // Grupos de adicionais são do item: excluir o item apaga os
        // grupos (e as opções deles) em cascata.
        builder.HasMany(i => i.OptionGroups)
            .WithOne(g => g.MenuItem)
            .HasForeignKey(g => g.MenuItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // FK do lote é Restrict de propósito: cascade aqui + cascade via
        // categorias seria "multiple cascade paths", que o SQL Server
        // recusa. A exclusão do local é lógica (IsActive), então o
        // Restrict nunca bloqueia o fluxo normal.
        builder.HasOne(i => i.ParkingLot)
            .WithMany()
            .HasForeignKey(i => i.ParkingLotId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
