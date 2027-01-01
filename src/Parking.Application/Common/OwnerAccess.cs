using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Common;

/// <summary>
/// Regras compartilhadas do acesso de dono de estabelecimento, usadas por
/// cadastro (AuthService), área da conta (AccountService), administração
/// (AdminService) e pela trava de criação de local (ParkingLotService):
/// códigos da API, quem pode cadastrar locais, mapeamento da solicitação
/// gravada e validação dos dados do estabelecimento pretendido.
/// </summary>
public static class OwnerAccess
{
    /// <summary>Código da API do status: "none"/"pending"/"approved"/"rejected".</summary>
    public static string StatusCode(OwnerAccessStatus status) => status switch
    {
        OwnerAccessStatus.Pending => "pending",
        OwnerAccessStatus.Approved => "approved",
        OwnerAccessStatus.Rejected => "rejected",
        _ => "none",
    };

    /// <summary>
    /// Pode cadastrar locais: dono aprovado ou conta administradora
    /// (Admin:Emails no servidor, independente do status). Visitante,
    /// pending e rejected não podem — a trava é no servidor, na criação.
    /// </summary>
    public static bool CanCreatePlaces(User user, AdminOptions adminOptions) =>
        user.OwnerAccessStatus == OwnerAccessStatus.Approved
        || adminOptions.IsAdmin(user.Email);

    /// <summary>
    /// Última solicitação gravada na conta, ou null se nunca pediu
    /// (visitante, ou dono aprovado pelo grandfather/seed).
    /// </summary>
    public static OwnerRequestResponse? ToResponse(User user) =>
        user.OwnerRequestedAtUtc is null
            ? null
            : new OwnerRequestResponse(
                user.OwnerRequestEstablishmentName,
                user.OwnerRequestPlaceType is { } type ? PlaceTypeCode(type) : null,
                user.OwnerRequestCity,
                user.OwnerRequestPhone,
                user.OwnerRejectionReason,
                AsUtc(user.OwnerRequestedAtUtc),
                AsUtc(user.OwnerReviewedAtUtc));

    /// <summary>Código da API do tipo de local ("parking", "beachKiosk", "bar", "pizzeria", "cafe", "beautyStudio", "iceCreamShop", "bakery", "perfumery", "steakhouse").</summary>
    public static string PlaceTypeCode(PlaceType type) => type switch
    {
        PlaceType.BeachKiosk => "beachKiosk",
        PlaceType.Bar => "bar",
        PlaceType.Pizzeria => "pizzeria",
        PlaceType.Cafe => "cafe",
        PlaceType.BeautyStudio => "beautyStudio",
        PlaceType.IceCreamShop => "iceCreamShop",
        PlaceType.Bakery => "bakery",
        PlaceType.Perfumery => "perfumery",
        PlaceType.Steakhouse => "steakhouse",
        _ => "parking",
    };

    /// <summary>
    /// Valida os dados da solicitação (nome 2–120, cidade 2–80, telefone
    /// 8–20 caracteres, placeType válido) e devolve os valores aparados.
    /// Inválido/ausente é <see cref="ValidationException"/> (400 { error }
    /// em português) — no cadastro, a conta não é criada.
    /// </summary>
    public static (string EstablishmentName, PlaceType PlaceType, string City, string Phone)
        ValidateRequest(OwnerRequestRequest? request, string missingMessage)
    {
        if (request is null)
            throw new ValidationException(missingMessage);

        var establishmentName = request.EstablishmentName?.Trim() ?? string.Empty;
        if (establishmentName.Length < 2)
            throw new ValidationException(
                "Informe o nome do estabelecimento (pelo menos 2 caracteres).");
        if (establishmentName.Length > 120)
            throw new ValidationException(
                "O nome do estabelecimento deve ter no máximo 120 caracteres.");

        var placeType = ParsePlaceType(request.PlaceType);

        var city = request.City?.Trim() ?? string.Empty;
        if (city.Length < 2)
            throw new ValidationException(
                "Informe a cidade do estabelecimento (pelo menos 2 caracteres).");
        if (city.Length > 80)
            throw new ValidationException(
                "A cidade deve ter no máximo 80 caracteres.");

        var phone = request.Phone?.Trim() ?? string.Empty;
        if (phone.Length < 8)
            throw new ValidationException(
                "Informe um telefone de contato válido (pelo menos 8 caracteres).");
        if (phone.Length > 20)
            throw new ValidationException(
                "O telefone deve ter no máximo 20 caracteres.");

        return (establishmentName, placeType, city, phone);
    }

    private static PlaceType ParsePlaceType(string? placeType)
    {
        if (string.IsNullOrWhiteSpace(placeType))
            throw new ValidationException(
                "Informe o tipo do estabelecimento: \"parking\" (estacionamento), " +
                "\"beachKiosk\" (quiosque de praia), \"bar\", \"pizzeria\" " +
                "(pizzaria), \"cafe\" (café), \"beautyStudio\" (estúdio de beleza) " +
                "\"iceCreamShop\" (sorveteria), \"bakery\" (padaria), \"perfumery\" (perfumaria) ou \"steakhouse\" (churrascaria).");
        return placeType.Trim().ToLowerInvariant() switch
        {
            "parking" => PlaceType.Parking,
            "beachkiosk" => PlaceType.BeachKiosk,
            "bar" => PlaceType.Bar,
            "pizzeria" => PlaceType.Pizzeria,
            "cafe" => PlaceType.Cafe,
            "beautystudio" => PlaceType.BeautyStudio,
            "icecreamshop" => PlaceType.IceCreamShop,
            "bakery" => PlaceType.Bakery,
            "perfumery" => PlaceType.Perfumery,
            "steakhouse" => PlaceType.Steakhouse,
            _ => throw new ValidationException(
                $"Tipo de estabelecimento inválido: \"{placeType.Trim()}\". " +
                "Valores válidos: \"parking\" (estacionamento), \"beachKiosk\" " +
                "(quiosque de praia), \"bar\", \"pizzeria\" (pizzaria), " +
                "\"cafe\" (café), \"beautyStudio\" (estúdio de beleza) " +
                "\"iceCreamShop\" (sorveteria), \"bakery\" (padaria), \"perfumery\" (perfumaria) ou \"steakhouse\" (churrascaria)."),
        };
    }

    /// <summary>Instante como UTC para o JSON sair com Z (banco pode devolver Unspecified).</summary>
    public static DateTime? AsUtc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Utc } => value,
        { Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
        { } unspecified => DateTime.SpecifyKind(unspecified, DateTimeKind.Utc),
    };
}
