using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

/// <summary>
/// Adicionais por item da comanda: grupo (tamanho/adicionais, com
/// obrigatório/mínimo/máximo) e opções com delta que soma ao preço
/// base. Cascata item → grupo → opção; excluir categoria/item limpa
/// tudo. Sem FK para o local (o item já carrega o ParkingLotId) — e
/// sem caminho novo de cascata a partir do local, então o SQL Server
/// não reclama de multiple cascade paths (local → categoria → item →
/// grupo é um caminho só; a FK direta item → local é Restrict).
/// </summary>
public class MenuItemOptionGroupConfiguration
    : IEntityTypeConfiguration<MenuItemOptionGroup>
{
    public void Configure(EntityTypeBuilder<MenuItemOptionGroup> builder)
    {
        builder.ToTable("MenuItemOptionGroups");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Name)
            .HasMaxLength(MenuItemOptionGroup.MaxNameLength).IsRequired();
        builder.Property(g => g.Required).IsRequired();
        builder.Property(g => g.MinSelections).IsRequired();
        builder.Property(g => g.MaxSelections).IsRequired();
        builder.Property(g => g.SortOrder).IsRequired();
        builder.Property(g => g.CreatedAtUtc).IsRequired();
        builder.Property(g => g.UpdatedAtUtc).IsRequired();
        // EffectiveMinSelections é calculado, não coluna.
        builder.Ignore(g => g.EffectiveMinSelections);

        // Grupos do item na ordem do editor.
        builder.HasIndex(g => new { g.MenuItemId, g.SortOrder });

        builder.HasMany(g => g.Options)
            .WithOne(o => o.Group)
            .HasForeignKey(o => o.GroupId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MenuItemOptionConfiguration
    : IEntityTypeConfiguration<MenuItemOption>
{
    public void Configure(EntityTypeBuilder<MenuItemOption> builder)
    {
        builder.ToTable("MenuItemOptions");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Name)
            .HasMaxLength(MenuItemOption.MaxNameLength).IsRequired();
        // decimal(10,2)/numeric(10,2), como os demais preços; nunca negativo.
        builder.Property(o => o.PriceDelta).HasPrecision(10, 2).IsRequired();
        builder.Property(o => o.IsAvailable).IsRequired();
        builder.Property(o => o.SortOrder).IsRequired();
        builder.Property(o => o.CreatedAtUtc).IsRequired();
        builder.Property(o => o.UpdatedAtUtc).IsRequired();

        // Opções do grupo na ordem do editor.
        builder.HasIndex(o => new { o.GroupId, o.SortOrder });
    }
}
