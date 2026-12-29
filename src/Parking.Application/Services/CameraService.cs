using System.Net;
using System.Net.Sockets;
using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Câmeras dos locais (estacionamento, quiosque ou bar — qualquer tipo):
/// o dono cadastra até <see cref="MaxCamerasPerLot"/> URLs HTTPS de
/// transmissão (HLS .m3u8 ou snapshot .jpg/.jpeg/.png/.webp) e decide
/// quais são públicas (aparecem no detalhe público) e quais são privadas
/// (só ele vê).
///
/// O servidor NUNCA busca nem faz proxy da URL — só valida o formato,
/// então não há SSRF aqui: quem conecta na origem é o navegador do
/// visitante (a origem precisa servir HTTPS com CORS liberado).
/// Validação forte mesmo assim, porque a URL vai parar no navegador de
/// terceiros: só https, sem usuário/senha embutidos, sem localhost,
/// *.local, nome interno sem domínio nem IP literal privado/reservado/
/// loopback/link-local (v4 e v6, inclusive formas ofuscadas tipo
/// 0x7f000001). Erros 400 em português nomeando o problema.
///
/// Consentimento: câmera pública exige consentAccepted=true (criar
/// pública, tornar pública ou trocar a URL de uma pública), e o aceite
/// fica carimbado em ConsentAcceptedAt (UTC). Privada pode ser criada
/// sem aceite (carimbo null até tornar pública); renomear uma pública
/// sem trocar a URL não exige aceite novo e preserva o carimbo original.
///
/// Ordenadas por sortOrder sem buracos (criar entra no fim; excluir
/// renumera; reordenar exige exatamente os ids existentes, sem repetir).
/// </summary>
public class CameraService(IParkingLotRepository parkingLots,
    IPlaceCameraRepository cameras, PlanGate planGate,
    TimeProvider timeProvider)
{
    /// <summary>Máximo de câmeras por local (qualquer tipo).</summary>
    public const int MaxCamerasPerLot = 4;

    // ----- leitura -----

    /// <summary>Câmeras do local do dono, ordenadas. Outro dono: 404.</summary>
    public async Task<IReadOnlyList<PlaceCameraResponse>> ListMineAsync(Guid ownerId,
        Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var list = await cameras.ListByLotAsync(lot.Id, cancellationToken);
        return list.Select(ToResponse).ToList();
    }

    // ----- escrita -----

    /// <summary>Cria a câmera no fim da lista (teto de 4 por local).</summary>
    public async Task<PlaceCameraResponse> CreateAsync(Guid ownerId, Guid parkingLotId,
        UpsertPlaceCameraRequest request, CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        // Trava de plano: câmeras são Pro/Multi (criar, editar e
        // publicar). Câmera já publicada continua visível sem plano
        // (grandfather); excluir e reordenar são sempre permitidos.
        await planGate.RequireAsync(ownerId, PlanFeature.Cameras,
            cancellationToken);
        var fields = ParseFields(request);
        if (fields.IsPublic && !fields.ConsentAccepted)
            throw new ValidationException(ConsentRequiredMessage);

        var existing = await cameras.ListByLotAsync(lot.Id, cancellationToken);
        if (existing.Count >= MaxCamerasPerLot)
            throw new ValidationException(
                $"Cada local comporta no máximo {MaxCamerasPerLot} câmeras. " +
                "Exclua uma câmera para cadastrar outra.");

        var now = NowUtc();
        var camera = PlaceCamera.Create(lot.Id, fields.Name, fields.StreamUrl,
            fields.Kind, fields.IsPublic, existing.Count,
            fields.ConsentAccepted ? now : null, now);
        // Via DbSet, não só pela navegação: câmera nova com Id já
        // preenchido adicionada a um lote rastreado viraria Modified
        // (UPDATE em vez de INSERT) — a lição dos horários da semana.
        cameras.Add(camera);
        await cameras.SaveChangesAsync(cancellationToken);
        return ToResponse(camera);
    }

    /// <summary>
    /// Edita a câmera (substitui os campos). Tornar pública ou trocar a
    /// URL de uma câmera pública exige consentAccepted=true e recarimba o
    /// aceite; renomear sem trocar a URL preserva o carimbo original.
    /// </summary>
    public async Task<PlaceCameraResponse> UpdateAsync(Guid ownerId, Guid parkingLotId,
        Guid cameraId, UpsertPlaceCameraRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        // Editar/tornar pública também é Pro/Multi.
        await planGate.RequireAsync(ownerId, PlanFeature.Cameras,
            cancellationToken);
        var fields = ParseFields(request);
        var existing = await cameras.ListByLotAsync(lot.Id, cancellationToken);
        var camera = FindCamera(existing, cameraId);

        var now = NowUtc();
        var needsConsent = fields.IsPublic
            && (!camera.IsPublic
                || !string.Equals(fields.StreamUrl, camera.StreamUrl,
                    StringComparison.Ordinal)
                || camera.ConsentAcceptedAt is null);
        if (needsConsent && !fields.ConsentAccepted)
            throw new ValidationException(ConsentRequiredMessage);

        // Aceite novo carimba agora; sem aceite novo, o carimbo anterior
        // fica (inclusive ao tornar privada — é o registro do aceite).
        var consentAcceptedAt = fields.ConsentAccepted ? now : camera.ConsentAcceptedAt;
        camera.Update(fields.Name, fields.StreamUrl, fields.Kind, fields.IsPublic,
            consentAcceptedAt, now);
        await cameras.SaveChangesAsync(cancellationToken);
        return ToResponse(camera);
    }

    /// <summary>Exclui a câmera e renumera as restantes.</summary>
    public async Task DeleteAsync(Guid ownerId, Guid parkingLotId, Guid cameraId,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var existing = await cameras.ListByLotAsync(lot.Id, cancellationToken);
        var camera = FindCamera(existing, cameraId);

        cameras.Remove(camera);
        Renumber(existing.Where(c => c.Id != camera.Id).ToList());
        await cameras.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Reordena as câmeras: a lista precisa trazer os ids de TODAS as
    /// câmeras do local, sem repetir. Devolve a lista já reordenada.
    /// </summary>
    public async Task<IReadOnlyList<PlaceCameraResponse>> ReorderAsync(Guid ownerId,
        Guid parkingLotId, ReorderPlaceCamerasRequest request,
        CancellationToken cancellationToken = default)
    {
        var lot = await GetOwnedLotAsync(ownerId, parkingLotId, cancellationToken);
        var existing = await cameras.ListByLotAsync(lot.Id, cancellationToken);
        var byId = existing.ToDictionary(c => c.Id);
        if (request.CameraIds is null
            || request.CameraIds.Count != byId.Count
            || request.CameraIds.Distinct().Count() != request.CameraIds.Count
            || request.CameraIds.Any(id => !byId.ContainsKey(id)))
            throw new ValidationException(
                "A nova ordem deve trazer os ids de todas as câmeras do local, " +
                "sem repetir e sem câmera de outro local.");

        var ordered = request.CameraIds.Select(id => byId[id]).ToList();
        Renumber(ordered);
        await cameras.SaveChangesAsync(cancellationToken);
        return ordered.Select(ToResponse).ToList();
    }

    // ----- apoio -----

    private const string ConsentRequiredMessage =
        "Para exibir a câmera publicamente é preciso aceitar a responsabilidade " +
        "pelas imagens (consentAccepted: true): você confirma que tem o direito " +
        "de transmitir essas imagens e que elas não expõem a privacidade de " +
        "ninguém. Sem o aceite, cadastre a câmera como privada.";

    /// <summary>
    /// Local do dono (qualquer tipo pode ter câmera). Inexistente, inativo
    /// ou de outro dono: 404 (não confirma a existência).
    /// </summary>
    private async Task<ParkingLot> GetOwnedLotAsync(Guid ownerId, Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetByIdAsync(parkingLotId, cancellationToken);
        if (lot is null || !lot.IsActive || lot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");
        return lot;
    }

    private static PlaceCamera FindCamera(IReadOnlyList<PlaceCamera> existing,
        Guid cameraId) =>
        existing.FirstOrDefault(c => c.Id == cameraId)
        ?? throw new NotFoundException("Câmera não encontrada.");

    /// <summary>Fecha os buracos da ordem (0, 1, 2...) na lista já ordenada.</summary>
    private static void Renumber(IReadOnlyList<PlaceCamera> ordered)
    {
        for (var index = 0; index < ordered.Count; index++)
            ordered[index].SetSortOrder(index);
    }

    // ----- validações de entrada (400 em português, antes de gravar) -----

    private record CameraFields(string Name, string StreamUrl, PlaceCameraKind Kind,
        bool IsPublic, bool ConsentAccepted);

    private static CameraFields ParseFields(UpsertPlaceCameraRequest request)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Any(char.IsControl))
            throw new ValidationException(
                "Nome da câmera contém caracteres de controle não permitidos.");
        if (name.Length is < PlaceCamera.MinNameLength or > PlaceCamera.MaxNameLength)
            throw new ValidationException(
                $"Nome da câmera deve ter de {PlaceCamera.MinNameLength} a " +
                $"{PlaceCamera.MaxNameLength} caracteres.");

        var uri = ParseStreamUrl(request.StreamUrl);
        var kind = ParseKind(request.Kind, uri);
        return new CameraFields(name, request.StreamUrl!.Trim(), kind,
            request.IsPublic ?? false, request.ConsentAccepted ?? false);
    }

    /// <summary>
    /// Tipo da câmera: kind informado precisa ser "hls"/"snapshot" e
    /// concordar com a extensão conhecida da URL (.m3u8 = hls;
    /// .jpg/.jpeg/.png/.webp = snapshot; a query de URL assinada não
    /// conta). Sem kind, a extensão decide; sem extensão conhecida e sem
    /// kind, 400 pedindo o tipo.
    /// </summary>
    private static PlaceCameraKind ParseKind(string? kindCode, Uri uri)
    {
        PlaceCameraKind? informed = null;
        if (!string.IsNullOrWhiteSpace(kindCode))
        {
            informed = kindCode.Trim().ToLowerInvariant() switch
            {
                "hls" => PlaceCameraKind.Hls,
                "snapshot" => PlaceCameraKind.Snapshot,
                _ => throw new ValidationException(
                    "Tipo da câmera (kind) inválido: use \"hls\" (vídeo ao vivo, " +
                    "playlist .m3u8) ou \"snapshot\" (imagem .jpg/.jpeg/.png/.webp " +
                    "atualizada de tempos em tempos)."),
            };
        }

        var path = uri.AbsolutePath;
        var lastSegment = path[(path.LastIndexOf('/') + 1)..];
        var dot = lastSegment.LastIndexOf('.');
        var extension = dot > 0
            ? lastSegment[dot..].ToLowerInvariant()
            : string.Empty;
        PlaceCameraKind? detected = extension switch
        {
            ".m3u8" => PlaceCameraKind.Hls,
            ".jpg" or ".jpeg" or ".png" or ".webp" => PlaceCameraKind.Snapshot,
            _ => null,
        };

        if (detected is { } knownKind)
        {
            if (informed is { } informedKind && informedKind != knownKind)
                throw new ValidationException(
                    $"O tipo informado (kind: \"{KindCode(informedKind)}\") não combina " +
                    $"com a extensão da URL ({extension} é " +
                    $"\"{KindCode(knownKind)}\"). Corrija o tipo ou a URL.");
            return knownKind;
        }

        return informed ?? throw new ValidationException(
            "Não deu para identificar o tipo da transmissão pela URL: ela não " +
            "termina em .m3u8 (vídeo ao vivo) nem em .jpg/.jpeg/.png/.webp " +
            "(imagem). Informe o tipo no campo kind: \"hls\" ou \"snapshot\".");
    }

    /// <summary>
    /// URL da transmissão: só HTTPS público de verdade. O servidor não
    /// busca a URL (sem SSRF) — mas ela vai para o navegador de
    /// terceiros, então endereço interno/privado não entra: nada de
    /// localhost, *.local, nome sem domínio nem IP literal privado,
    /// reservado, loopback ou link-local.
    /// </summary>
    private static Uri ParseStreamUrl(string? streamUrl)
    {
        var trimmed = streamUrl?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            throw new ValidationException(
                "Informe a URL da transmissão (streamUrl), ex.: " +
                "https://cameras.exemplo.com.br/entrada.m3u8.");
        if (trimmed.Length > PlaceCamera.MaxStreamUrlLength)
            throw new ValidationException(
                $"URL da transmissão (streamUrl) deve ter no máximo " +
                $"{PlaceCamera.MaxStreamUrlLength} caracteres.");
        if (trimmed.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new ValidationException(
                "URL da transmissão (streamUrl) contém espaços ou caracteres " +
                "de controle não permitidos.");
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || string.IsNullOrEmpty(uri.Host))
            throw new ValidationException(
                "URL da transmissão (streamUrl) inválida. Informe o endereço " +
                "completo, ex.: https://cameras.exemplo.com.br/entrada.m3u8.");
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            throw new ValidationException(
                "URL da transmissão (streamUrl) precisa usar HTTPS " +
                "(começar com https://). Endereço http://, rtsp:// ou outro " +
                "esquema não é aceito: a câmera precisa estar atrás de um " +
                "serviço HTTPS público (nunca exponha a porta da câmera " +
                "direto na internet).");
        if (!string.IsNullOrEmpty(uri.UserInfo))
            throw new ValidationException(
                "URL da transmissão (streamUrl) não pode conter usuário/senha " +
                "embutidos (https://usuario:senha@...). Remova a credencial " +
                "da URL — ela ficaria visível para qualquer visitante.");
        if (!string.IsNullOrEmpty(uri.Fragment))
            throw new ValidationException(
                "URL da transmissão (streamUrl) não pode conter fragmento " +
                "(o trecho depois de #). Remova o fragmento da URL.");
        if (uri.Port == 0)
            throw new ValidationException(
                "URL da transmissão (streamUrl) tem porta inválida.");

        ValidateHost(uri);
        return uri;
    }

    private static void ValidateHost(Uri uri)
    {
        // Ponto final (FQDN absoluto) não muda o destino: "localhost."
        // continua sendo localhost.
        var host = uri.Host.TrimEnd('.').ToLowerInvariant();
        if (host.Length == 0)
            throw InvalidHost();

        if (uri.HostNameType == UriHostNameType.IPv6)
        {
            if (!IPAddress.TryParse(host, out var ipv6)
                || IsNonPublicIp(ipv6))
                throw NonPublicHost();
            return;
        }

        if (uri.HostNameType == UriHostNameType.IPv4)
        {
            if (!IPAddress.TryParse(host, out var ipv4)
                || IsNonPublicIp(ipv4))
                throw NonPublicHost();
            return;
        }

        // Formas ofuscadas de IPv4 que o navegador resolve como IP
        // (0x7f000001, 2130706433, 0177.0.0.1, 127.1): decodifica como
        // inet_aton e aplica a mesma regra; forma numérica não canônica
        // não entra de qualquer jeito, mesmo apontando para IP público.
        if (TryDecodeNumericIpv4(host, out var decoded))
        {
            if (IsNonPublicIp(decoded))
                throw NonPublicHost();
            throw new ValidationException(
                "URL da transmissão (streamUrl) tem o endereço IP em formato " +
                "não usual. Use o nome do domínio (ex.: " +
                "cameras.exemplo.com.br) ou o IP público no formato " +
                "comum de quatro números separados por ponto.");
        }

        if (host == "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal)
            || host.EndsWith(".local", StringComparison.Ordinal))
            throw NonPublicHost();

        // Nome sem domínio (ex.: "camera1", "servidor-interno") é nome de
        // rede interna: endereço público tem domínio com ponto.
        if (!host.Contains('.'))
            throw NonPublicHost();

        // Rótulos de domínio comuns: letras, dígitos e hífen, sem rótulo
        // vazio nem começando/terminando com hífen. Underscore, "%" e
        // afins são nome interno ou ofuscação.
        foreach (var label in host.Split('.'))
        {
            if (label.Length is 0 or > 63
                || label.StartsWith('-') || label.EndsWith('-')
                || label.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
                throw InvalidHost();
        }
        if (host.Length > 253)
            throw InvalidHost();
    }

    private static ValidationException InvalidHost() => new(
        "URL da transmissão (streamUrl) tem um endereço (host) inválido. " +
        "Use o domínio público da transmissão, ex.: " +
        "https://cameras.exemplo.com.br/entrada.m3u8.");

    private static ValidationException NonPublicHost() => new(
        "URL da transmissão (streamUrl) aponta para um endereço interno ou " +
        "privado (localhost, rede local ou IP reservado), que o navegador " +
        "do visitante não alcança. A câmera precisa estar publicada num " +
        "endereço HTTPS público — nunca exponha a porta da câmera direto " +
        "na internet.");

    /// <summary>
    /// Decodifica IPv4 nas formas que o navegador aceita além do formato
    /// comum: 1 a 4 partes numéricas em decimal, octal (0...) ou hex
    /// (0x...), com a última parte ocupando os bytes restantes
    /// (inet_aton). Retorna false se algum rótulo não for numérico.
    /// </summary>
    private static bool TryDecodeNumericIpv4(string host, out IPAddress address)
    {
        address = IPAddress.None;
        var parts = host.Split('.');
        if (parts.Length > 4)
            return false;

        var values = new ulong[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!TryParseNumericPart(parts[i], out values[i]))
                return false;
        }

        // Cada parte menos a última é um byte; a última ocupa o resto.
        for (var i = 0; i < values.Length - 1; i++)
        {
            if (values[i] > 255)
                return false;
        }
        var lastBytes = 4 - (values.Length - 1);
        if (values[^1] >= 1UL << (8 * lastBytes))
            return false;

        var bytes = new byte[4];
        for (var i = 0; i < values.Length - 1; i++)
            bytes[i] = (byte)values[i];
        var last = values[^1];
        for (var i = 3; i >= values.Length - 1; i--)
        {
            bytes[i] = (byte)(last & 0xFF);
            last >>= 8;
        }
        address = new IPAddress(bytes);
        return true;
    }

    private static bool TryParseNumericPart(string part, out ulong value)
    {
        value = 0;
        if (part.Length == 0)
            return false;

        var digits = part;
        var radix = 10;
        if (part.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            digits = part[2..];
            radix = 16;
        }
        else if (part.Length > 1 && part[0] == '0')
        {
            digits = part[1..];
            radix = 8;
        }
        if (digits.Length == 0)
            return part == "0" || part.Equals("0x0", StringComparison.OrdinalIgnoreCase);

        foreach (var c in digits)
        {
            var digit = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'f' => c - 'a' + 10,
                >= 'A' and <= 'F' => c - 'A' + 10,
                _ => -1,
            };
            if (digit < 0 || digit >= radix)
                return false;
            value = value * (ulong)radix + (ulong)digit;
            if (value > uint.MaxValue)
                return false;
        }
        return true;
    }

    /// <summary>
    /// IP que não é endereço público da internet: privado, loopback,
    /// link-local, CGNAT, documentação, benchmarking, multicast,
    /// reservado — v4 e v6 (incluindo v4 embutido em v6 mapeado/
    /// compatível).
    /// </summary>
    private static bool IsNonPublicIp(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv4MappedToIPv6)
                return IsNonPublicIp(address.MapToIPv4());
            if (IPAddress.IPv6Loopback.Equals(address)
                || IPAddress.IPv6Any.Equals(address)
                || address.IsIPv6LinkLocal
                || address.IsIPv6Multicast
                || address.IsIPv6SiteLocal)
                return true;

            var bytes = address.GetAddressBytes();
            // ::a.b.c.d (compatível, obsoleto): os 12 primeiros bytes
            // zerados — o que vale é o IPv4 embutido.
            if (bytes.Take(12).All(b => b == 0))
                return IsNonPublicIp(new IPAddress(bytes.Skip(12).ToArray()));
            // fc00::/7 unique local; 100::/64 discard; 2001:db8::/32
            // documentação; 64:ff9b::/96 e 64:ff9b:1::/48 NAT64 (embute
            // IPv4); 2001::/32 Teredo e 2002::/16 6to4 (embutem IPv4).
            if ((bytes[0] & 0xFE) == 0xFC)
                return true;
            if (bytes[0] == 0x01 && bytes[1] == 0x00
                && bytes.Skip(2).Take(6).All(b => b == 0))
                return true;
            if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D
                && bytes[3] == 0xB8)
                return true;
            if (bytes[0] == 0x00 && bytes[1] == 0x64 && bytes[2] == 0xFF
                && bytes[3] == 0x9B)
                return true;
            if (bytes[0] == 0x20 && bytes[1] == 0x01
                && bytes[2] == 0x00 && bytes[3] == 0x00)
                return true;
            if (bytes[0] == 0x20 && bytes[1] == 0x02)
                return true;
            return false;
        }

        var v4 = address.GetAddressBytes();
        return v4[0] switch
        {
            0 => true,                                   // 0.0.0.0/8 "esta rede"
            10 => true,                                  // privado
            100 => v4[1] is >= 64 and <= 127,            // 100.64.0.0/10 CGNAT
            127 => true,                                 // loopback
            169 => v4[1] == 254,                         // link-local
            172 => v4[1] is >= 16 and <= 31,             // privado
            192 => v4[1] == 168                          // privado
                   || (v4[1] == 0 && v4[2] == 0)         // 192.0.0.0/24 especial
                   || (v4[1] == 0 && v4[2] == 2)         // TEST-NET-1
                   || (v4[1] == 88 && v4[2] == 99),      // 6to4 relay (obsoleto)
            198 => (v4[1] is 18 or 19)                   // benchmarking
                   || (v4[1] == 51 && v4[2] == 100),     // TEST-NET-2
            203 => v4[1] == 0 && v4[2] == 113,           // TEST-NET-3
            >= 224 => true,                              // multicast + reservado
            _ => false,
        };
    }

    // ----- DTOs -----

    /// <summary>Código da API do tipo da câmera ("hls"/"snapshot").</summary>
    internal static string KindCode(PlaceCameraKind kind) =>
        kind == PlaceCameraKind.Snapshot ? "snapshot" : "hls";

    internal static PlaceCameraResponse ToResponse(PlaceCamera camera) => new(
        camera.Id, camera.Name, camera.StreamUrl, KindCode(camera.Kind),
        camera.IsPublic, camera.SortOrder,
        AsUtc(camera.ConsentAcceptedAt),
        AsUtc(camera.CreatedAtUtc), AsUtc(camera.UpdatedAtUtc));

    /// <summary>Câmera pública para o DTO público (privada nunca entra).</summary>
    internal static PublicPlaceCameraResponse ToPublicResponse(PlaceCamera camera) => new(
        camera.Id, camera.Name, camera.StreamUrl, KindCode(camera.Kind),
        camera.SortOrder);

    private static DateTime AsUtc(DateTime value) =>
        DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime? AsUtc(DateTime? value) =>
        value is { } dateTime ? AsUtc(dateTime) : null;

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
