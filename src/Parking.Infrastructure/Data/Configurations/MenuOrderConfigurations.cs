using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Configurations;

/// <summary>
/// Comanda digital (pedido pelo cardápio com validação no local):
/// configuração por local (inclui Pix manual), mesas com token de QR
/// (só hash), sessões de validação de presença e pedidos com snapshot
/// de itens/adicionais, pagamento e partes da divisão. FKs em
/// cascata do local e da conta (excluir conta/local apaga a comanda
/// junto) — sem multiple cascade paths porque conta → local é
/// Restrict. TableId/MenuItemId dos pedidos e da sessão são
/// denormalizados SEM FK de propósito: o histórico sobrevive à
/// exclusão da mesa/item pelo snapshot, e FK ali criaria multiple
/// cascade paths no SQL Server (local → pedido → item e local →
/// categoria → item do cardápio → linha do pedido).
/// </summary>
public class MenuOrderSettingsConfiguration
    : IEntityTypeConfiguration<MenuOrderSettings>
{
    public void Configure(EntityTypeBuilder<MenuOrderSettings> builder)
    {
        builder.ToTable("MenuOrderSettings");
        builder.HasKey(s => s.ParkingLotId);
        builder.Property(s => s.Enabled).IsRequired();
        builder.Property(s => s.ValidationMode)
            .HasMaxLength(MenuOrderSettings.MaxValidationModeLength)
            .IsRequired();
        builder.Property(s => s.CodeHash)
            .HasMaxLength(MenuOrderSettings.MaxCodeHashLength);
        builder.Property(s => s.CodeExpiresAtUtc);
        builder.Property(s => s.CodeValidHours);
        // Pix manual: modo + chave/nome/cidade do recebedor. Linhas
        // antigas nascem "off" pelo default da coluna.
        builder.Property(s => s.PixMode)
            .HasMaxLength(MenuOrderSettings.MaxPixModeLength)
            .HasDefaultValue(MenuOrderPixModes.Off).IsRequired();
        builder.Property(s => s.PixKey)
            .HasMaxLength(MenuOrderSettings.MaxPixKeyLength);
        builder.Property(s => s.PixReceiverName)
            .HasMaxLength(MenuOrderSettings.MaxPixReceiverNameLength);
        builder.Property(s => s.PixReceiverCity)
            .HasMaxLength(MenuOrderSettings.MaxPixReceiverCityLength);
        builder.Ignore(s => s.HasUsablePix);
        builder.Property(s => s.CreatedAtUtc).IsRequired();
        builder.Property(s => s.UpdatedAtUtc).IsRequired();

        builder.HasOne(s => s.ParkingLot)
            .WithMany()
            .HasForeignKey(s => s.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MenuOrderTableConfiguration
    : IEntityTypeConfiguration<MenuOrderTable>
{
    public void Configure(EntityTypeBuilder<MenuOrderTable> builder)
    {
        builder.ToTable("MenuOrderTables");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Name)
            .HasMaxLength(MenuOrderTable.MaxNameLength).IsRequired();
        builder.Property(t => t.TokenHash)
            .HasMaxLength(MenuOrderTable.MaxTokenHashLength).IsRequired();
        builder.Property(t => t.IsActive).IsRequired();
        builder.Property(t => t.CreatedAtUtc).IsRequired();
        builder.Property(t => t.UpdatedAtUtc).IsRequired();

        // QR lido: mesa ativa do local pelo hash do token.
        builder.HasIndex(t => new { t.ParkingLotId, t.TokenHash });
        // Lista do dono na ordem de criação.
        builder.HasIndex(t => new { t.ParkingLotId, t.CreatedAtUtc });

        builder.HasOne(t => t.ParkingLot)
            .WithMany()
            .HasForeignKey(t => t.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MenuOrderValidationConfiguration
    : IEntityTypeConfiguration<MenuOrderValidation>
{
    public void Configure(EntityTypeBuilder<MenuOrderValidation> builder)
    {
        builder.ToTable("MenuOrderValidations");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Method)
            .HasMaxLength(MenuOrderValidation.MaxMethodLength).IsRequired();
        builder.Property(v => v.TableName)
            .HasMaxLength(MenuOrderTable.MaxNameLength);
        builder.Property(v => v.CredentialHash)
            .HasMaxLength(MenuOrderValidation.MaxCredentialHashLength);
        builder.Property(v => v.CreatedAtUtc).IsRequired();
        builder.Property(v => v.ExpiresAtUtc).IsRequired();

        // Sessões vigentes da conta no local (conferência a cada pedido).
        builder.HasIndex(v => new { v.UserId, v.ParkingLotId, v.ExpiresAtUtc });
        // Derrubar sessões ao excluir a mesa.
        builder.HasIndex(v => v.TableId);

        builder.HasOne(v => v.User)
            .WithMany()
            .HasForeignKey(v => v.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(v => v.ParkingLot)
            .WithMany()
            .HasForeignKey(v => v.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MenuOrderConfiguration : IEntityTypeConfiguration<MenuOrder>
{
    public void Configure(EntityTypeBuilder<MenuOrder> builder)
    {
        builder.ToTable("MenuOrders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.PlaceName)
            .HasMaxLength(MenuOrder.MaxPlaceNameLength).IsRequired();
        builder.Property(o => o.TableName)
            .HasMaxLength(MenuOrder.MaxTableNameLength);
        builder.Property(o => o.Status).HasMaxLength(20).IsRequired();
        builder.Property(o => o.Note).HasMaxLength(MenuOrder.MaxNoteLength);
        builder.Property(o => o.StatusReason)
            .HasMaxLength(MenuOrder.MaxStatusReasonLength);
        builder.Property(o => o.Total).HasPrecision(12, 2).IsRequired();
        // Pagamento: método/status + snapshot do Pix (pedidos antigos
        // nascem payAtPlace/unpaid pelos defaults) e divisão.
        builder.Property(o => o.PaymentMethod)
            .HasMaxLength(MenuOrder.MaxPaymentMethodLength)
            .HasDefaultValue(MenuOrderPaymentMethods.PayAtPlace).IsRequired();
        builder.Property(o => o.PaymentStatus)
            .HasMaxLength(MenuOrder.MaxPaymentStatusLength)
            .HasDefaultValue(MenuOrderPaymentStatuses.Unpaid).IsRequired();
        builder.Property(o => o.PixKey)
            .HasMaxLength(MenuOrderSettings.MaxPixKeyLength);
        builder.Property(o => o.PixReceiverName)
            .HasMaxLength(MenuOrderSettings.MaxPixReceiverNameLength);
        builder.Property(o => o.PixReceiverCity)
            .HasMaxLength(MenuOrderSettings.MaxPixReceiverCityLength);
        builder.Property(o => o.PixAmount).HasPrecision(12, 2);
        builder.Property(o => o.PixTxId)
            .HasMaxLength(MenuOrder.MaxPixTxIdLength);
        builder.Property(o => o.SplitPeople);
        builder.Property(o => o.StockSettled)
            .HasDefaultValue(false).IsRequired();
        // RefundPending é calculado, não coluna.
        builder.Ignore(o => o.RefundPending);
        builder.Property(o => o.CreatedAtUtc).IsRequired();
        builder.Property(o => o.UpdatedAtUtc).IsRequired();
        builder.Property(o => o.DecidedAtUtc);

        // Fila/histórico do dono e tetos anti-spam.
        builder.HasIndex(o => new { o.ParkingLotId, o.Status, o.CreatedAtUtc });
        builder.HasIndex(o => new { o.UserId, o.ParkingLotId, o.CreatedAtUtc });
        // Meus pedidos (recentes primeiro).
        builder.HasIndex(o => new { o.UserId, o.CreatedAtUtc });

        builder.HasOne(o => o.ParkingLot)
            .WithMany()
            .HasForeignKey(o => o.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(o => o.User)
            .WithMany()
            .HasForeignKey(o => o.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.Items)
            .WithOne(i => i.MenuOrder)
            .HasForeignKey(i => i.MenuOrderId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.SplitParts)
            .WithOne(part => part.MenuOrder)
            .HasForeignKey(part => part.MenuOrderId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MenuOrderItemConfiguration
    : IEntityTypeConfiguration<MenuOrderItem>
{
    public void Configure(EntityTypeBuilder<MenuOrderItem> builder)
    {
        builder.ToTable("MenuOrderItems");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Name)
            .HasMaxLength(MenuOrderItem.MaxNameLength).IsRequired();
        builder.Property(i => i.UnitPrice).HasPrecision(10, 2).IsRequired();
        builder.Property(i => i.Quantity).IsRequired();
        builder.Property(i => i.Note)
            .HasMaxLength(MenuOrderItem.MaxNoteLength);
        builder.Property(i => i.StockDecremented)
            .HasDefaultValue(false).IsRequired();
        // LineTotal é calculado (UnitPrice × Quantity), não coluna.
        builder.Ignore(i => i.LineTotal);

        builder.HasIndex(i => i.MenuOrderId);
        builder.HasIndex(i => i.MenuItemId);

        builder.HasMany(i => i.Options)
            .WithOne(o => o.MenuOrderItem)
            .HasForeignKey(o => o.MenuOrderItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// Adicional congelado na linha do pedido (snapshot de grupo/opção/
/// delta). MenuItemOptionId é denormalizado sem FK, como o
/// MenuItemId da linha: excluir a opção do cardápio não apaga o
/// histórico.
/// </summary>
public class MenuOrderItemOptionConfiguration
    : IEntityTypeConfiguration<MenuOrderItemOption>
{
    public void Configure(EntityTypeBuilder<MenuOrderItemOption> builder)
    {
        builder.ToTable("MenuOrderItemOptions");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.GroupName)
            .HasMaxLength(MenuOrderItemOption.MaxGroupNameLength)
            .IsRequired();
        builder.Property(o => o.OptionName)
            .HasMaxLength(MenuOrderItemOption.MaxOptionNameLength)
            .IsRequired();
        builder.Property(o => o.PriceDelta).HasPrecision(10, 2).IsRequired();

        builder.HasIndex(o => o.MenuOrderItemId);
    }
}

/// <summary>
/// Parte da divisão da conta: valor em centavos exatos, status de
/// pagamento próprio e snapshot do Pix da parte. Índice único
/// (pedido, índice) — parte repetida não existe nem por corrida.
/// </summary>
public class MenuOrderSplitPartConfiguration
    : IEntityTypeConfiguration<MenuOrderSplitPart>
{
    public void Configure(EntityTypeBuilder<MenuOrderSplitPart> builder)
    {
        builder.ToTable("MenuOrderSplitParts");
        builder.HasKey(part => part.Id);
        builder.Property(part => part.Index).IsRequired();
        builder.Property(part => part.Amount).HasPrecision(12, 2).IsRequired();
        builder.Property(part => part.PaymentStatus)
            .HasMaxLength(MenuOrder.MaxPaymentStatusLength).IsRequired();
        builder.Property(part => part.PixKey)
            .HasMaxLength(MenuOrderSettings.MaxPixKeyLength);
        builder.Property(part => part.PixReceiverName)
            .HasMaxLength(MenuOrderSettings.MaxPixReceiverNameLength);
        builder.Property(part => part.PixReceiverCity)
            .HasMaxLength(MenuOrderSettings.MaxPixReceiverCityLength);
        builder.Property(part => part.PixTxId)
            .HasMaxLength(MenuOrder.MaxPixTxIdLength);
        builder.Ignore(part => part.HasPix);
        builder.Property(part => part.CreatedAtUtc).IsRequired();
        builder.Property(part => part.UpdatedAtUtc).IsRequired();

        builder.HasIndex(part => new { part.MenuOrderId, part.Index })
            .IsUnique();
    }
}
