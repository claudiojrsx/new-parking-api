using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Clima e condição do mar na página pública do quiosque de praia
/// (GET /public/parking-lots/{id}/weather, sem login).
///
/// Só quiosque ativo E aprovado tem clima: inexistente, pendente,
/// recusado, suspenso, desativado, estacionamento e bar respondem o
/// mesmo 404 genérico do detalhe público — a rota não vaza a existência
/// de local que não está no ar, nem confirma o tipo de quem está.
/// As condições vêm do <see cref="IPlaceWeatherProvider"/> (Open-Meteo
/// com cache por grade de coordenadas); as duas fontes fora do ar
/// viram 503 com mensagem em português, para o front esconder o card
/// sem tratar como erro do local.
/// </summary>
public class PlaceWeatherService(IParkingLotRepository parkingLots,
    IPlaceWeatherProvider weatherProvider)
{
    /// <summary>Clima/mar atuais do quiosque público; 404 fora do ar ou não-quiosque, 503 sem fonte.</summary>
    public async Task<PublicWeatherResponse> GetPublicAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        // GetActiveByIdAsync já recorta ativo + aprovado (o mesmo recorte
        // do detalhe/cardápio/agenda públicos).
        var lot = await parkingLots.GetActiveByIdAsync(parkingLotId, cancellationToken);
        if (lot is null)
            throw new NotFoundException("Local não encontrado.");

        // Previsão para todos os tipos; condição do mar só no quiosque.
        return await weatherProvider.GetCurrentAsync(
                lot.Latitude, lot.Longitude,
                includeMarine: lot.Type == PlaceType.BeachKiosk, cancellationToken)
            ?? throw new ServiceUnavailableException(
                "Clima e mar indisponíveis no momento.");
    }
}
