using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Parking.Application.Interfaces;
using Parking.Application.Services;
using Parking.Domain.Entities;

namespace Parking.Infrastructure.Data.Seed;

/// <summary>Resumo de uma execução do seed de demonstração (com recorte por tipo).</summary>
public record DemoSeedResult(bool UserCreated, string DemoUserName,
    int LotsCreated, int LotsAlreadyExisted, int AmenitiesFilled,
    int ParkingCreated, int ParkingAlreadyExisted,
    int BeachKiosksCreated, int BeachKiosksAlreadyExisted,
    int BarsCreated, int BarsAlreadyExisted,
    int EventsCreated, int ReviewsCreated,
    int PhotosCreated, int PhotoLotsFilled,
    int MenusCreated, int MenuItemsCreated, int CamerasCreated,
    int CouponsCreated, int PlaceEventsCreated, int RewardsCreated = 0,
    int ReservationsEnabledCount = 0,
    int PizzeriasCreated = 0, int PizzeriasAlreadyExisted = 0,
    int CafesCreated = 0, int CafesAlreadyExisted = 0,
    int BeautyStudiosCreated = 0, int BeautyStudiosAlreadyExisted = 0,
    int IceCreamShopsCreated = 0, int IceCreamShopsAlreadyExisted = 0,
    int BakeriesCreated = 0, int BakeriesAlreadyExisted = 0,
    int PerfumeriesCreated = 0, int PerfumeriesAlreadyExisted = 0,
    int StudioProfessionalsCreated = 0,
    int MenuOrderTablesCreated = 0);

/// <summary>
/// Seed de demonstração: usuário dono demo + 36 locais fictícios — 12
/// estacionamentos, 6 quiosques de praia, 6 bares, 2 pizzarias, 2 cafés,
/// 2 estúdios de beleza, 2 sorveterias, 2 padarias e 2 perfumarias
/// (nomes inventados, sem
/// marcas reais; os endereços de exemplo ficam em bairros de Santos, mas
/// é só dado de demonstração — o sistema é para várias cidades) — para
/// exercitar busca, mapa, galeria de fotos e "aberto agora" com volume de
/// verdade em todos os tipos.
///
/// Só roda quando chamado explicitamente (<c>--seed</c>, ver Program.cs) e
/// só em Development. É <b>idempotente</b>: o usuário demo é localizado pelo
/// e-mail e cada local por tipo + nome + bairro dentro da conta demo.
/// Rodar de novo não duplica nada e <b>não sobrescreve</b> edições feitas nos
/// exemplos (vagas, fotos, horários, descrição) — apenas completa o que
/// estiver faltando. Quem rodou o seed antigo (só os 12 estacionamentos,
/// já com fotos/avaliações/métricas) ganha <b>só</b> os 12 locais novos,
/// completos: as guardas de fotos, avaliações e histórico são <b>por
/// lote</b>, então lote antigo que já tem qualquer foto/avaliação/evento
/// fica intocado e só lote sem nada daquilo recebe o conteúdo fictício.
/// Os exemplos nascem <b>sem CEP</b> (<c>postalCode: null</c>) de
/// propósito: os endereços são fictícios e inventar um CEP plausível
/// poderia apontar para um endereço real de outra pessoa; o dono
/// preenche o CEP de verdade ao cadastrar/editar.
/// </summary>
public class DemoDataSeeder(ParkingDbContext db, IPasswordHasher passwordHasher,
    IPhotoStorage photoStorage)
{
    public const string DemoName = "Locais de Exemplo";
    public const string DemoEmail = "demo@parking.local";
    public const string DemoPassword = "Parking123!";

    /// <summary>
    /// Código curto da comanda digital do quiosque de exemplo (seed só
    /// em Development): conhecido de propósito para testar o pedido
    /// pelo cardápio sem precisar gerar outro — nunca usar em local de
    /// verdade. Documentado no README.
    /// </summary>
    public const string DemoMenuOrderCode = "MARE42";

    /// <summary>
    /// Chave Pix FICTÍCIA do quiosque de exemplo (seed só em
    /// Development, modo optional): domínio .local não recebe Pix de
    /// verdade — é só para ver o copia-e-cola nascer. Nunca usar em
    /// local de verdade.
    /// </summary>
    public const string DemoPixKey = "exemplo@mare.local";

    /// <summary>Nome da câmera pública de demonstração do seed.</summary>
    public const string DemoCameraName = "Câmera de demonstração";
    /// <summary>
    /// Stream HLS de teste público da Mux (CORS liberado), usado na
    /// câmera de demonstração: vídeo de exemplo, não é câmera de verdade.
    /// </summary>
    public const string DemoCameraStreamUrl =
        "https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8";

    public async Task<DemoSeedResult> SeedAsync(CancellationToken cancellationToken = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == DemoEmail, cancellationToken);
        var userCreated = user is null;
        if (user is null)
        {
            user = User.Create(DemoName, DemoEmail, passwordHasher.Hash(DemoPassword));
            db.Users.Add(user);
        }
        // Conta demo é dona aprovada (senão a trava de criação barraria
        // gerenciar os exemplos); idempotente se ela já existia.
        user.ApproveOwnerAccessAsDemoSeed();
        // Conta demo no plano multi (sem validade): os exemplos têm
        // cupons, recompensa de pontos, câmeras, reservas e agenda, e
        // a trava de plano não pode barrar a demonstração local.
        user.SetPlanAsDemoSeed();

        // Chave de idempotência dos exemplos: tipo + nome + bairro, dentro
        // da conta demo. Os estacionamentos do seed antigo têm Type
        // "parking" (default da migration) e continuam casando.
        var existingByKey = (await db.ParkingLots
                .Include(p => p.Photos)
                .Where(p => p.OwnerId == user.Id)
                .ToListAsync(cancellationToken))
            .ToDictionary(p => Key(p.Type, p.Name, p.Neighborhood));

        var createdByType = new Dictionary<PlaceType, int>();
        var existingByType = new Dictionary<PlaceType, int>();
        var amenitiesFilled = 0;
        var demoLots = new List<(ParkingLot Lot, DemoLot Spec, int Index)>();
        for (var index = 0; index < DemoLots.Length; index++)
        {
            var spec = DemoLots[index];
            if (existingByKey.TryGetValue(Key(spec.Type, spec.Name, spec.Neighborhood),
                    out var existing))
            {
                existingByType[spec.Type] = existingByType.GetValueOrDefault(spec.Type) + 1;
                // Exemplo criado antes das comodidades existir: preenche as
                // do seed só se estiver sem nenhuma. Se já tiver alguma
                // (edição do dono), não mexe.
                if (existing.Amenities == Amenities.None && spec.Amenities != Amenities.None)
                {
                    existing.SetAmenities(spec.Amenities);
                    amenitiesFilled++;
                }
                demoLots.Add((existing, spec, index));
                continue;
            }

            var lot = ParkingLot.Create(user.Id, spec.Type, spec.Name, spec.Address,
                spec.Neighborhood, spec.Latitude, spec.Longitude, phone: null,
                whatsApp: null, openingHours: null);
            // Demais tipos: tabela e vagas nascem zeradas (registros
            // internos sem significado; o que vale é faixa + movimento).
            lot.AttachPriceTable(PriceTable.Create(lot.Id, spec.FirstHour, spec.AdditionalHour,
                spec.DailyRate, spec.MonthlyRate));
            lot.AttachAvailability(Availability.Create(lot.Id, spec.TotalSpots, spec.AvailableSpots));
            lot.SetAmenities(spec.Amenities);
            lot.SetDescription(spec.Description);
            lot.SetPriceLevel(spec.PriceLevel);
            // Movimento fictício carimbado há alguns minutos (variando por
            // lote), como se o dono tivesse acabado de informar.
            lot.SetLiveStatus(spec.LiveStatus,
                DateTime.UtcNow.AddMinutes(-(12 + index * 7)));
            lot.SetTags(spec.Tags);
            if (spec.Hours is not null)
                lot.SetWeeklyHours(spec.Hours(lot.Id));

            // Grafo novo inteiro (dono já rastreado ou novo): Add marca tudo
            // como Added, inclusive preços, vagas e horários.
            db.ParkingLots.Add(lot);
            demoLots.Add((lot, spec, index));
            createdByType[spec.Type] = createdByType.GetValueOrDefault(spec.Type) + 1;
        }

        // Exemplos nascem aprovados (fictícios, precisam aparecer na
        // busca para testar); idempotente para quem já tinha o seed.
        foreach (var (demoLot, _, _) in demoLots)
            demoLot.ApproveAsDemoSeed();

        var created = createdByType.Values.Sum();
        var alreadyExisted = existingByType.Values.Sum();

        await db.SaveChangesAsync(cancellationToken);

        // Câmeras de demonstração: uma pública num estacionamento de
        // exemplo e uma num quiosque de exemplo (stream HLS de teste da
        // Mux), só onde o local ainda não tiver câmera nenhuma. Vem antes
        // do histórico para os eventos cameraView nascerem só onde há
        // câmera pública de verdade.
        var camerasCreated = await SeedDemoCamerasAsync(demoLots, cancellationToken);

        // Campanhas de cupom de exemplo: uma no primeiro local de cada
        // tipo, só onde o local ainda não tiver campanha
        // nenhuma. Sem cupom pego fictício: código de exemplo poluindo a
        // base não ajuda ninguém — quem testar pega o dele de verdade.
        var couponsCreated = await SeedDemoCouponsAsync(demoLots, cancellationToken);

        // Recompensa de fidelidade de exemplo: uma campanha com custo de
        // 50 pontos num local de exemplo que ainda não tenha recompensa
        // nenhuma. Sem ponto fictício para ninguém e sem aviso da
        // central: seed não gera notificação nem saldo.
        var rewardsCreated = await SeedDemoRewardAsync(demoLots, cancellationToken);

        // Reservas de mesa/vaga/horário de exemplo: ligadas nos 2
        // primeiros de cada tipo reservável (capacidades
        // 10/8/6/8/6/4/6/6; perfumaria sem reserva), só onde ainda
        // estiver desligado. Sem reserva fictícia e sem aviso: quem
        // testar pede a dele de verdade com outra conta.
        var reservationsEnabled = await SeedDemoReservationsAsync(
            demoLots, cancellationToken);

        // Agenda de eventos de exemplo nos quiosques/bares (e uma
        // promoção num estacionamento), só onde o local ainda não tiver
        // NENHUM evento. Sem aviso da central: seed não gera notificação.
        var placeEventsCreated = await SeedDemoPlaceEventsAsync(demoLots, cancellationToken);

        // Histórico de métricas dos exemplos, POR LOTE: só gera para lote
        // demo que ainda não tem NENHUM evento. É o que permite a quem já
        // tinha os 12 estacionamentos com histórico ganhar os quiosques/
        // bares novos já com métricas, sem regenerar (nem duplicar) o
        // histórico dos antigos nem apagar evento real registrado depois.
        var demoLotIds = demoLots.Select(d => d.Lot.Id).ToList();
        var lotsWithEvents = (await db.ParkingLotEvents
                .Where(e => demoLotIds.Contains(e.ParkingLotId))
                .Select(e => e.ParkingLotId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var lotsWithoutEvents = demoLots
            .Where(d => !lotsWithEvents.Contains(d.Lot.Id))
            .ToList();
        var eventsCreated = 0;
        if (lotsWithoutEvents.Count > 0)
        {
            var lotsWithPublicCamera = (await db.PlaceCameras
                    .Where(c => demoLotIds.Contains(c.ParkingLotId) && c.IsPublic)
                    .Select(c => c.ParkingLotId)
                    .Distinct()
                    .ToListAsync(cancellationToken))
                .ToHashSet();
            var historical = GenerateHistoricalEvents(lotsWithoutEvents,
                lotsWithPublicCamera);
            db.ParkingLotEvents.AddRange(historical);
            await db.SaveChangesAsync(cancellationToken);
            eventsCreated = historical.Count;
        }

        // Avaliações fictícias dos exemplos: mesmo critério por lote do
        // histórico — só gera para lote demo sem NENHUMA avaliação. Rodar
        // de novo não duplica nem apaga avaliação real.
        var lotsWithReviews = (await db.Reviews
                .Where(r => demoLotIds.Contains(r.ParkingLotId))
                .Select(r => r.ParkingLotId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var lotsWithoutReviews = demoLots
            .Where(d => !lotsWithReviews.Contains(d.Lot.Id))
            .ToList();
        var reviewsCreated = 0;
        if (lotsWithoutReviews.Count > 0)
        {
            var demoReviews = GenerateDemoReviews(lotsWithoutReviews);
            db.Reviews.AddRange(demoReviews);
            await db.SaveChangesAsync(cancellationToken);
            reviewsCreated = demoReviews.Count;
        }

        // Galeria de fotos dos exemplos: imagens abstratas no tema,
        // embutidas no assembly (Data/Seed/Assets) e copiadas para os
        // uploads pelo mesmo IPhotoStorage do upload real. Só preenche
        // lote SEM nenhuma foto e sem capa: rodar de novo não duplica nem
        // mexe em foto real que o dono tenha colocado nos exemplos. Lote
        // com capa legada (PhotoUrl sem galeria) só ganha o registro da
        // capa na galeria, sem foto de exemplo por cima.
        var (photosCreated, photoLotsFilled) =
            await SeedDemoPhotosAsync(demoLots, cancellationToken);

        // Cardápios/serviços fictícios dos exemplos que não são
        // estacionamento: mesmo
        // critério por lote — só gera onde ainda não houver categoria
        // nenhuma. Cardápio já montado/editado (mesmo que só uma
        // categoria vazia criada pelo dono) fica intocado.
        var (menusCreated, menuItemsCreated) =
            await SeedDemoMenusAsync(demoLots, cancellationToken);

        // Agenda de verdade de exemplo no primeiro estúdio: 2
        // profissionais (uma atende tudo, outra só unhas/sobrancelhas),
        // jornada própria e agenda ligada com confirmação automática.
        // Só onde ainda não houver profissional nenhum — rodar de novo
        // não duplica nem religa o que o dono desligou.
        var studioProfessionalsCreated =
            await SeedDemoStudioBookingAsync(demoLots, cancellationToken);

        // Comanda digital de exemplo no primeiro quiosque: pedidos
        // ligados (modo both), código conhecido de demonstração e 4
        // mesas com QR. Só onde ainda não houver mesa nenhuma — rodar
        // de novo não duplica nem religa o que o dono desligou. Sem
        // pedido fictício nem aviso.
        var menuOrderTablesCreated =
            await SeedDemoMenuOrderingAsync(demoLots, cancellationToken);

        return new DemoSeedResult(userCreated, user.Name, created, alreadyExisted,
            amenitiesFilled,
            createdByType.GetValueOrDefault(PlaceType.Parking),
            existingByType.GetValueOrDefault(PlaceType.Parking),
            createdByType.GetValueOrDefault(PlaceType.BeachKiosk),
            existingByType.GetValueOrDefault(PlaceType.BeachKiosk),
            createdByType.GetValueOrDefault(PlaceType.Bar),
            existingByType.GetValueOrDefault(PlaceType.Bar),
            eventsCreated, reviewsCreated, photosCreated, photoLotsFilled,
            menusCreated, menuItemsCreated, camerasCreated, couponsCreated,
            placeEventsCreated, rewardsCreated, reservationsEnabled,
            createdByType.GetValueOrDefault(PlaceType.Pizzeria),
            existingByType.GetValueOrDefault(PlaceType.Pizzeria),
            createdByType.GetValueOrDefault(PlaceType.Cafe),
            existingByType.GetValueOrDefault(PlaceType.Cafe),
            createdByType.GetValueOrDefault(PlaceType.BeautyStudio),
            existingByType.GetValueOrDefault(PlaceType.BeautyStudio),
            createdByType.GetValueOrDefault(PlaceType.IceCreamShop),
            existingByType.GetValueOrDefault(PlaceType.IceCreamShop),
            createdByType.GetValueOrDefault(PlaceType.Bakery),
            existingByType.GetValueOrDefault(PlaceType.Bakery),
            createdByType.GetValueOrDefault(PlaceType.Perfumery),
            existingByType.GetValueOrDefault(PlaceType.Perfumery),
            studioProfessionalsCreated, menuOrderTablesCreated);
    }

    /// <summary>
    /// Câmera pública de demonstração em dois exemplos: o primeiro
    /// estacionamento e o primeiro quiosque da lista, com o stream HLS
    /// de teste público da Mux (<see cref="DemoCameraStreamUrl"/>, CORS
    /// liberado — vídeo de exemplo, não é câmera de verdade) e o aceite
    /// carimbado. Idempotente por lote: só cria onde o local ainda não
    /// tiver NENHUMA câmera — câmera real ou editada nunca é tocada, e
    /// rodar de novo não duplica.
    /// </summary>
    private async Task<int> SeedDemoCamerasAsync(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        CancellationToken cancellationToken)
    {
        var targets = new[]
            {
                demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.Parking),
                demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.BeachKiosk),
            }
            .Where(d => d.Lot is not null)
            .Select(d => d.Lot)
            .ToList();
        if (targets.Count == 0)
            return 0;

        var targetIds = targets.Select(lot => lot.Id).ToList();
        var lotsWithCamera = (await db.PlaceCameras
                .Where(c => targetIds.Contains(c.ParkingLotId))
                .Select(c => c.ParkingLotId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var now = DateTime.UtcNow;
        var created = 0;
        foreach (var lot in targets)
        {
            if (lotsWithCamera.Contains(lot.Id))
                continue;
            // Via DbSet: câmera nova com Id já preenchido adicionada só
            // pela navegação viraria Modified (UPDATE em vez de INSERT).
            db.PlaceCameras.Add(PlaceCamera.Create(lot.Id, DemoCameraName,
                DemoCameraStreamUrl, PlaceCameraKind.Hls, isPublic: true,
                sortOrder: 0, consentAcceptedAtUtc: now, now));
            created++;
        }

        if (created > 0)
            await db.SaveChangesAsync(cancellationToken);
        return created;
    }

    /// <summary>
    /// Campanhas de cupom de exemplo no primeiro local de cada tipo:
    /// estacionamento ("10% na primeira hora"), quiosque
    /// ("Caipirinha em dobro"), bar ("Porção grátis acima de
    /// R$ 80"), pizzaria, café, estúdio de beleza, sorveteria, padaria
    /// e perfumaria, ativas e
    /// válidas por
    /// 60 dias a partir da primeira execução
    /// do seed. Idempotente por lote: só cria onde o local ainda não tiver
    /// NENHUMA campanha — campanha real ou editada nunca é tocada, rodar de
    /// novo não duplica nem renova a validade, e nenhum cupom pego
    /// fictício é gerado.
    /// </summary>
    private async Task<int> SeedDemoCouponsAsync(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        CancellationToken cancellationToken)
    {
        var targets = new (ParkingLot? Lot, string Title, string Description, int UsageLimit)[]
        {
            (demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.Parking).Lot,
                "10% na primeira hora",
                "Mostre o código na saída e ganhe 10% de desconto na primeira hora. " +
                "Um cupom por veículo, não acumulativo com outras promoções.", 100),
            (demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.BeachKiosk).Lot,
                "Caipirinha em dobro",
                "Peça uma caipirinha e a segunda é por conta da casa. " +
                "Válido para consumo no quiosque, um cupom por mesa.", 50),
            (demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.Bar).Lot,
                "Porção grátis acima de R$ 80",
                "Em contas acima de R$ 80, uma porção da casa é grátis. " +
                "Mostre o código ao fechar a conta, um cupom por mesa.", 50),
            (demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.Pizzeria).Lot,
                "Pizza doce grátis no rodízio",
                "No rodízio, mostre o código e ganhe uma pizza doce pequena " +
                "para a mesa. Um cupom por mesa, válido no salão.", 50),
            (demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.Cafe).Lot,
                "Café coado em dobro",
                "Peça um café coado e o segundo é por conta da casa. " +
                "Válido para consumo no local, um cupom por pessoa.", 50),
            (demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.BeautyStudio).Lot,
                "10% na primeira manicure",
                "Mostre o código no atendimento e ganhe 10% de desconto na " +
                "primeira manicure. Um cupom por pessoa.", 50),
            (demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.IceCreamShop).Lot,
                "Segunda bola grátis",
                "Na compra de uma bola no copinho ou na casquinha, mostre o " +
                "código e a segunda bola é por conta da casa. Um cupom por pessoa.", 50),
            (demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.Bakery).Lot,
                "Café da manhã com pão de queijo grátis",
                "No café da manhã completo, mostre o código e ganhe um pão " +
                "de queijo da casa. Um cupom por pessoa, válido até as 11h.", 50),
            (demoLots.FirstOrDefault(d => d.Spec.Type == PlaceType.Perfumery).Lot,
                "15% no kit presente",
                "Mostre o código e ganhe 15% de desconto no kit presente, " +
                "com embalagem para presente inclusa. Um cupom por pessoa.", 50),
        };
        var targetIds = targets
            .Where(t => t.Lot is not null)
            .Select(t => t.Lot!.Id)
            .ToList();
        if (targetIds.Count == 0)
            return 0;

        var lotsWithCampaign = (await db.CouponCampaigns
                .Where(c => targetIds.Contains(c.ParkingLotId))
                .Select(c => c.ParkingLotId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var now = DateTime.UtcNow;
        var created = 0;
        foreach (var (lot, title, description, usageLimit) in targets)
        {
            if (lot is null || lotsWithCampaign.Contains(lot.Id))
                continue;
            // Via DbSet: campanha nova com Id já preenchido adicionada só
            // pela navegação viraria Modified (UPDATE em vez de INSERT).
            db.CouponCampaigns.Add(CouponCampaign.Create(lot.Id, title, description,
                startsAtUtc: null, endsAtUtc: now.AddDays(60), usageLimit,
                isActive: true, now));
            created++;
        }

        if (created > 0)
            await db.SaveChangesAsync(cancellationToken);
        return created;
    }

    /// <summary>
    /// Recompensa de fidelidade de exemplo: uma campanha com custo de
    /// 50 pontos no primeiro estacionamento de exemplo, ativa e válida
    /// por 60 dias a partir da primeira execução. Idempotente: só cria
    /// se NENHUM local de exemplo tiver campanha-recompensa ainda (se o
    /// dono já criou a dele num exemplo, o seed não cria outra; rodar
    /// de novo não duplica nem renova a validade). Nenhum ponto
    /// fictício é creditado e nenhum aviso da central é gerado — quem
    /// testar ganha pontos de verdade usando cupom vinculado.
    /// </summary>
    private async Task<int> SeedDemoRewardAsync(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        CancellationToken cancellationToken)
    {
        var demoLotIds = demoLots.Select(d => d.Lot.Id).ToList();
        var alreadyHasReward = await db.CouponCampaigns.AnyAsync(
            c => demoLotIds.Contains(c.ParkingLotId) && c.PointsCost != null,
            cancellationToken);
        if (alreadyHasReward)
            return 0;

        var target = demoLots
            .FirstOrDefault(d => d.Spec.Type == PlaceType.Parking).Lot
            ?? demoLots.FirstOrDefault().Lot;
        if (target is null)
            return 0;

        var now = DateTime.UtcNow;
        // Via DbSet: campanha nova com Id já preenchido adicionada só
        // pela navegação viraria Modified (UPDATE em vez de INSERT).
        db.CouponCampaigns.Add(CouponCampaign.Create(target.Id,
            "Recompensa de fidelidade (exemplo)",
            "Troque 50 pontos de fidelidade por esta recompensa de exemplo. " +
            "Você ganha 10 pontos cada vez que um cupom vinculado à sua " +
            "conta é validado no local.",
            startsAtUtc: null, endsAtUtc: now.AddDays(60), usageLimit: 50,
            isActive: true, now, pointsCost: 50));
        await db.SaveChangesAsync(cancellationToken);
        return 1;
    }

    /// <summary>
    /// Reservas de mesa/vaga/horário de exemplo: liga as reservas nos
    /// dois primeiros de cada tipo reservável da lista (estacionamento
    /// 10 vagas, quiosque 8 mesas, bar 6 mesas, pizzaria 8 mesas, café
    /// 6 mesas, estúdio de beleza 4 horários, sorveteria 6 mesas e
    /// padaria 6 mesas; perfumaria não tem reserva e fica fora),
    /// só onde ainda estiver desligado — local já ligado (pelo seed
    /// anterior ou pelo dono, com a capacidade que ele escolheu) fica
    /// intocado, então rodar de novo não muda nada. Nenhuma reserva
    /// fictícia é criada e nenhum aviso da central é gerado.
    /// </summary>
    private async Task<int> SeedDemoReservationsAsync(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        CancellationToken cancellationToken)
    {
        var targets = demoLots
            .Where(d => d.Spec.Type != PlaceType.Perfumery)
            .GroupBy(d => d.Spec.Type)
            .SelectMany(group => group.Take(2))
            .ToList();
        var enabled = 0;
        foreach (var (lot, spec, _) in targets)
        {
            if (lot.ReservationsEnabled)
                continue;
            var capacity = spec.Type switch
            {
                PlaceType.Parking => 10,
                PlaceType.BeachKiosk => 8,
                PlaceType.Bar => 6,
                PlaceType.Pizzeria => 8,
                PlaceType.Cafe => 6,
                PlaceType.BeautyStudio => 4,
                PlaceType.IceCreamShop => 6,
                PlaceType.Bakery => 6,
                _ => 6,
            };
            lot.SetReservationSettings(enabled: true, capacity);
            enabled++;
        }

        if (enabled > 0)
            await db.SaveChangesAsync(cancellationToken);
        return enabled;
    }

    /// <summary>
    /// Agenda de eventos de exemplo: cada local que não é
    /// estacionamento ganha dois
    /// semanais (happy hour de sexta, música de sábado, feijoada de
    /// domingo, jogo na TV...) e um único com data relativa ao dia do
    /// seed (hoje, amanhã ou no próximo sábado, girando por local) —
    /// assim uma base semeada do zero sempre tem "acontecendo hoje" na
    /// demo. O primeiro estacionamento ganha uma promoção semanal de
    /// sábado. Idempotente por lote: só cria onde o local ainda não
    /// tiver NENHUM evento — agenda real ou editada nunca é tocada,
    /// rodar de novo não duplica e evento único vencido NÃO é renovado
    /// (os semanais garantem a agenda viva para sempre). Nenhum aviso
    /// da central de alertas é gerado pelo seed.
    /// </summary>
    private async Task<int> SeedDemoPlaceEventsAsync(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        CancellationToken cancellationToken)
    {
        var targets = demoLots
            .Where(d => d.Spec.Type != PlaceType.Parking)
            .Concat(demoLots
                .Where(d => d.Spec.Type == PlaceType.Parking).Take(1))
            .ToList();
        if (targets.Count == 0)
            return 0;

        var targetIds = targets.Select(d => d.Lot.Id).ToList();
        var lotsWithEvent = (await db.PlaceEvents
                .Where(e => targetIds.Contains(e.ParkingLotId))
                .Select(e => e.ParkingLotId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var saoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        var todaySp = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, saoPaulo).DateTime);
        var now = DateTime.UtcNow;
        var created = 0;
        var positionByType = new Dictionary<PlaceType, int>();
        foreach (var (lot, spec, _) in targets)
        {
            var position = positionByType.GetValueOrDefault(spec.Type);
            positionByType[spec.Type] = position + 1;
            if (lotsWithEvent.Contains(lot.Id))
                continue;

            var firstEvent = true;
            foreach (var placeEvent in DemoPlaceEvents(lot.Id, spec.Type, position,
                         todaySp, now))
            {
                // Banner de exemplo no primeiro evento de cada local:
                // imagem abstrata embutida, pelo mesmo storage do upload
                // real — só em evento recém-criado pelo seed, rodar de
                // novo não mexe em banner que o dono tenha colocado.
                if (firstEvent)
                {
                    var assets = LoadSeedPhotoAssets();
                    if (assets.Count > 0)
                    {
                        var bytes = assets[position % assets.Count];
                        await using var content = new MemoryStream(bytes);
                        var url = await photoStorage.SaveEventImageAsync(
                            placeEvent.Id, content, ".jpg", cancellationToken);
                        placeEvent.SetImage(url, now);
                    }
                    firstEvent = false;
                }
                // Via DbSet: evento novo com Id já preenchido adicionado
                // só pela navegação viraria Modified (UPDATE em vez de
                // INSERT).
                db.PlaceEvents.Add(placeEvent);
                created++;
            }
        }

        if (created > 0)
            await db.SaveChangesAsync(cancellationToken);
        return created;
    }

    /// <summary>Eventos fictícios de um exemplo, variando pela posição no tipo.</summary>
    private static IEnumerable<PlaceEvent> DemoPlaceEvents(Guid lotId, PlaceType type,
        int position, DateOnly todaySp, DateTime nowUtc)
    {
        PlaceEvent Weekly(string title, PlaceEventCategory category,
            string description, DayOfWeek weekday, string start, string end) =>
            PlaceEvent.Create(lotId, title, category, description,
                PlaceEventRecurrence.Weekly, eventDate: null, weekday,
                TimeOnly.Parse(start), TimeOnly.Parse(end),
                isActive: true, nowUtc);

        PlaceEvent OneOff(string title, PlaceEventCategory category,
            string description, DateOnly date, string start, string end) =>
            PlaceEvent.Create(lotId, title, category, description,
                PlaceEventRecurrence.None, date, weekday: null,
                TimeOnly.Parse(start), TimeOnly.Parse(end),
                isActive: true, nowUtc);

        // Único relativo ao seed: hoje / amanhã / próximo sábado girando
        // por local — sempre há "hoje" numa base semeada do zero.
        var oneOffDate = (position % 3) switch
        {
            0 => todaySp,
            1 => todaySp.AddDays(1),
            _ => NextWeekday(todaySp, DayOfWeek.Saturday),
        };

        if (type == PlaceType.Parking)
        {
            yield return Weekly("Diária promocional de sábado",
                PlaceEventCategory.Promotion,
                "Todo sábado, diária com preço promocional para quem chega " +
                "até as 10h. Válido enquanto houver vaga.",
                DayOfWeek.Saturday, "08:00", "20:00");
            yield break;
        }

        if (type == PlaceType.BeachKiosk)
        {
            // Dois semanais por quiosque, girando o cardápio da agenda.
            var weekly = (position % 3) switch
            {
                0 => new[]
                {
                    Weekly("Música ao vivo pé na areia", PlaceEventCategory.LiveMusic,
                        "Samba e MPB ao vivo com os pés na areia, sem couvert.",
                        DayOfWeek.Saturday, "12:00", "16:00"),
                    Weekly("Feijoada de domingo", PlaceEventCategory.Feijoada,
                        "Feijoada completa servida na mesa, com couve, laranja " +
                        "e farofa crocante.",
                        DayOfWeek.Sunday, "11:30", "15:00"),
                },
                1 => new[]
                {
                    Weekly("Happy hour do pôr do sol", PlaceEventCategory.HappyHour,
                        "Caipirinha e cerveja com preço de happy hour para " +
                        "fechar o dia de praia.",
                        DayOfWeek.Friday, "17:00", "20:00"),
                    Weekly("Jogo na TV do quiosque", PlaceEventCategory.SportsTv,
                        "Os principais jogos do fim de semana na TV do quiosque, " +
                        "com porções para compartilhar.",
                        DayOfWeek.Saturday, "16:00", "18:00"),
                },
                _ => new[]
                {
                    Weekly("Feijoada de sábado", PlaceEventCategory.Feijoada,
                        "Feijoada caprichada todo sábado, com caipirinha de " +
                        "limão para acompanhar.",
                        DayOfWeek.Saturday, "11:30", "15:00"),
                    Weekly("Som acústico de domingo", PlaceEventCategory.LiveMusic,
                        "Voz e violão no almoço de domingo, repertório de " +
                        "clássicos da MPB.",
                        DayOfWeek.Sunday, "12:00", "15:00"),
                },
            };
            foreach (var placeEvent in weekly)
                yield return placeEvent;
            yield return OneOff("Pôr do sol com DJ convidado",
                PlaceEventCategory.Party,
                "DJ convidado tocando do fim da tarde até o anoitecer, " +
                "na areia em frente ao quiosque.",
                oneOffDate, "17:00", "21:00");
            yield break;
        }


        if (type == PlaceType.Pizzeria)
        {
            yield return Weekly("Rodízio de terça a quinta",
                PlaceEventCategory.Promotion,
                "Rodízio de pizzas salgadas e doces com preço promocional " +
                "de terça a quinta, no salão.",
                DayOfWeek.Tuesday, "18:00", "22:00");
            yield return (position % 2) switch
            {
                0 => Weekly("Voz e violão no sábado", PlaceEventCategory.LiveMusic,
                    "MPB ao vivo no salão, sem couvert para quem está no rodízio.",
                    DayOfWeek.Saturday, "19:30", "22:30"),
                _ => Weekly("Delivery em dobro na quarta", PlaceEventCategory.Promotion,
                    "Na quarta, a segunda pizza do delivery sai com metade do preço.",
                    DayOfWeek.Wednesday, "18:00", "23:00"),
            };
            yield return OneOff("Noite da pizza em dobro",
                PlaceEventCategory.Promotion,
                "Noite especial: pediu uma pizza grande no salão, a segunda " +
                "é por conta da casa.",
                oneOffDate, "18:00", "23:00");
            yield break;
        }

        if (type == PlaceType.Cafe)
        {
            yield return Weekly("Brunch de sábado",
                PlaceEventCategory.Other,
                "Brunch completo aos sábados: cafés, pães, frutas e bolo do dia.",
                DayOfWeek.Saturday, "08:00", "11:00");
            yield return (position % 2) switch
            {
                0 => Weekly("Clube do livro de quarta", PlaceEventCategory.Other,
                    "Encontro de leitura com café coado liberado para os participantes.",
                    DayOfWeek.Wednesday, "16:00", "18:00"),
                _ => Weekly("Café coado da tarde", PlaceEventCategory.Promotion,
                    "De segunda a sexta à tarde, café coado com preço promocional.",
                    DayOfWeek.Thursday, "15:00", "18:00"),
            };
            yield return OneOff("Degustação de cafés especiais",
                PlaceEventCategory.Other,
                "Degustação guiada de grãos da estação, com harmonização de doces.",
                oneOffDate, "10:00", "12:00");
            yield break;
        }

        if (type == PlaceType.BeautyStudio)
        {
            yield return Weekly("Terça da manicure",
                PlaceEventCategory.Promotion,
                "Toda terça, manicure com preço promocional para quem " +
                "agendar pelo aplicativo.",
                DayOfWeek.Tuesday, "09:00", "18:00");
            yield return (position % 2) switch
            {
                0 => Weekly("Quinta do design de sobrancelhas",
                    PlaceEventCategory.Promotion,
                    "Design de sobrancelhas com desconto às quintas, com horário marcado.",
                    DayOfWeek.Thursday, "09:00", "19:00"),
                _ => Weekly("Sábado da hidratação", PlaceEventCategory.Promotion,
                    "Hidratação capilar com preço especial aos sábados pela manhã.",
                    DayOfWeek.Saturday, "09:00", "13:00"),
            };
            yield return OneOff("Dia de beleza completo",
                PlaceEventCategory.Other,
                "Pacote especial com cabelo, unhas e sobrancelhas no mesmo " +
                "atendimento, com vagas limitadas.",
                oneOffDate, "09:00", "17:00");
            yield break;
        }

        if (type == PlaceType.Bakery)
        {
            yield return Weekly("Café da manhã reforçado no sábado",
                PlaceEventCategory.Promotion,
                "Sábado tem buffet de café da manhã com pães da casa, " +
                "frutas e suco natural até as 11h.",
                DayOfWeek.Saturday, "07:00", "11:00");
            yield return (position % 2) switch
            {
                0 => Weekly("Fornada de pão de fermentação natural",
                    PlaceEventCategory.Other,
                    "Quinta à tarde sai a fornada de fermentação natural, " +
                    "enquanto durar o estoque do dia.",
                    DayOfWeek.Thursday, "16:00", "19:00"),
                _ => Weekly("Encomendas de bolo com desconto",
                    PlaceEventCategory.Promotion,
                    "Encomendas de bolo para o fim de semana fechadas até " +
                    "quarta têm desconto especial.",
                    DayOfWeek.Wednesday, "08:00", "18:00"),
            };
            yield return OneOff("Festival de pães artesanais",
                PlaceEventCategory.Other,
                "Degustação de pães de fermentação natural e doces da " +
                "casa, em edição limitada.",
                oneOffDate, "08:00", "12:00");
            yield break;
        }

        if (type == PlaceType.Perfumery)
        {
            yield return Weekly("Sábado de amostras",
                PlaceEventCategory.Promotion,
                "Sábado tem amostras das fragrâncias da casa para " +
                "experimentar na loja, sem compromisso.",
                DayOfWeek.Saturday, "10:00", "16:00");
            yield return (position % 2) switch
            {
                0 => Weekly("Embalagem para presente grátis na quinta",
                    PlaceEventCategory.Promotion,
                    "Na quinta, kits e perfumes saem com embalagem para " +
                    "presente por conta da casa.",
                    DayOfWeek.Thursday, "10:00", "18:00"),
                _ => Weekly("Encomendas com desconto na quarta",
                    PlaceEventCategory.Promotion,
                    "Encomendas fechadas até quarta têm desconto especial " +
                    "e retirada na loja.",
                    DayOfWeek.Wednesday, "10:00", "18:00"),
            };
            yield return OneOff("Lançamento da fragrância da estação",
                PlaceEventCategory.Other,
                "Apresentação da fragrância nova, com tester e amostras " +
                "para quem passar na loja.",
                oneOffDate, "10:00", "17:00");
            yield break;
        }

        if (type == PlaceType.IceCreamShop)
        {
            yield return Weekly("Self-service em dobro na quarta",
                PlaceEventCategory.Promotion,
                "Na quarta, monte seu pote no self-service e o segundo " +
                "sai com metade do preço para acompanhar.",
                DayOfWeek.Wednesday, "15:00", "19:00");
            yield return (position % 2) switch
            {
                0 => Weekly("Tarde de açaí no sábado", PlaceEventCategory.Other,
                    "Açaí batido na hora com frutas da estação, sábado à tarde.",
                    DayOfWeek.Saturday, "15:00", "18:00"),
                _ => Weekly("Degustação de sabores na sexta", PlaceEventCategory.Other,
                    "Prove os sabores novos da semana em colherinhas, sem custo.",
                    DayOfWeek.Friday, "16:00", "19:00"),
            };
            yield return OneOff("Festival de gelato artesanal",
                PlaceEventCategory.Other,
                "Sabores especiais produzidos na casa, em edição limitada.",
                oneOffDate, "14:00", "20:00");
            yield break;
        }

        // Bares: happy hour de sexta sempre, mais um semanal girando.
        yield return Weekly("Happy hour de sexta", PlaceEventCategory.HappyHour,
            "Chope e drinks clássicos com preço de happy hour para abrir " +
            "o fim de semana.",
            DayOfWeek.Friday, "18:00", "21:00");
        yield return (position % 3) switch
        {
            0 => Weekly("Rock ao vivo no sábado", PlaceEventCategory.LiveMusic,
                "Banda da casa com clássicos do rock nacional e internacional, " +
                "sem couvert até as 21h.",
                DayOfWeek.Saturday, "20:00", "23:30"),
            1 => Weekly("Jogo na TV de quarta", PlaceEventCategory.SportsTv,
                "Futebol na TV toda quarta à noite, com porções e chope " +
                "gelado para a torcida.",
                DayOfWeek.Wednesday, "21:30", "23:30"),
            _ => Weekly("Noite de sábado até tarde", PlaceEventCategory.Party,
                "Pista aberta com DJ residente virando a madrugada de sábado.",
                DayOfWeek.Saturday, "22:00", "02:00"),
        };
        yield return OneOff("Show especial da casa", PlaceEventCategory.LiveMusic,
            "Apresentação especial com convidados da casa — chegue cedo " +
            "para garantir mesa.",
            oneOffDate, "20:00", "23:00");
    }

    /// <summary>Próxima data (hoje inclusive) com o dia da semana pedido.</summary>
    private static DateOnly NextWeekday(DateOnly from, DayOfWeek weekday)
    {
        var offset = ((int)weekday - (int)from.DayOfWeek + 7) % 7;
        return from.AddDays(offset);
    }

    /// <summary>
    /// Galeria fictícia dos exemplos: 3–5 imagens abstratas elegantes no
    /// tema (gradientes azul-petróleo/champanhe, geradas localmente e
    /// embutidas em Data/Seed/Assets — sem foto de banco de imagem nem URL
    /// externa), combinadas de forma variada por lote. Idempotente: lote
    /// que já tem qualquer foto (ou capa) fica como está.
    /// </summary>
    private async Task<(int PhotosCreated, int LotsFilled)> SeedDemoPhotosAsync(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        CancellationToken cancellationToken)
    {
        var assets = LoadSeedPhotoAssets();
        if (assets.Count == 0)
            return (0, 0);

        var photosCreated = 0;
        var lotsFilled = 0;
        foreach (var (lot, _, index) in demoLots)
        {
            if (lot.Photos.Count > 0)
                continue;

            if (lot.PhotoUrl is not null)
            {
                // Capa legada: incorpora como primeira foto da galeria,
                // sem adicionar imagem de exemplo por cima de foto real.
                var cover = ParkingLotPhoto.Create(lot.Id, lot.PhotoUrl, 0, DateTime.UtcNow);
                lot.Photos.Add(cover);
                db.ParkingLotPhotos.Add(cover);
                continue;
            }

            var count = 3 + index % 3; // 3, 4 ou 5 fotos, variando por lote
            var start = index * 3 % assets.Count;
            var newPhotos = new List<ParkingLotPhoto>();
            for (var i = 0; i < count; i++)
            {
                var asset = assets[(start + i) % assets.Count];
                await using var content = new MemoryStream(asset);
                var url = await photoStorage.SaveAsync(lot.Id, content, ".jpg",
                    cancellationToken);
                newPhotos.Add(ParkingLotPhoto.Create(lot.Id, url, i, DateTime.UtcNow));
            }

            foreach (var photo in newPhotos)
                lot.Photos.Add(photo);
            db.ParkingLotPhotos.AddRange(newPhotos);
            lot.SyncCoverFromGallery();
            photosCreated += newPhotos.Count;
            lotsFilled++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (photosCreated, lotsFilled);
    }

    /// <summary>
    /// Cardápio/catálogo fictício completo dos exemplos que não são
    /// estacionamento
    /// (<see cref="DemoMenus"/>): categorias típicas do perfil, itens com
    /// nomes/descrições/preços plausíveis, destaques, um esgotado em
    /// alguns e fotos abstratas no tema (mesmos assets embutidos da
    /// galeria, copiados pelo IPhotoStorage) em parte dos itens.
    /// Idempotente por lote: só gera onde ainda não houver NENHUMA
    /// categoria — cardápio real ou editado nunca é tocado, e rodar de
    /// novo não duplica.
    /// </summary>
    private async Task<(int MenusCreated, int ItemsCreated)> SeedDemoMenusAsync(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        CancellationToken cancellationToken)
    {
        var menuLots = demoLots
            .Where(d => d.Spec.Type != PlaceType.Parking)
            .ToList();
        if (menuLots.Count == 0)
            return (0, 0);

        var menuLotIds = menuLots.Select(d => d.Lot.Id).ToList();
        var lotsWithMenu = (await db.MenuCategories
                .Where(c => menuLotIds.Contains(c.ParkingLotId))
                .Select(c => c.ParkingLotId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var assets = LoadSeedPhotoAssets();
        var menusCreated = 0;
        var itemsCreated = 0;
        foreach (var (lot, spec, index) in menuLots)
        {
            if (lotsWithMenu.Contains(lot.Id)
                || !DemoMenus.ByLotName.TryGetValue(spec.Name, out var menuSpec))
                continue;

            var categories = new List<MenuCategory>();
            var items = new List<MenuItem>();
            var photoIndex = index * 2;
            for (var categoryOrder = 0; categoryOrder < menuSpec.Length; categoryOrder++)
            {
                var categorySpec = menuSpec[categoryOrder];
                var category = MenuCategory.Create(lot.Id, categorySpec.Name,
                    categoryOrder, DateTime.UtcNow);
                categories.Add(category);

                for (var itemOrder = 0; itemOrder < categorySpec.Items.Length; itemOrder++)
                {
                    var itemSpec = categorySpec.Items[itemOrder];
                    var item = MenuItem.Create(category.Id, lot.Id, itemSpec.Name,
                        itemSpec.Description, itemSpec.Price, itemSpec.Available,
                        itemSpec.Featured, itemOrder, DateTime.UtcNow,
                        itemSpec.DurationMinutes, itemSpec.StockQuantity);
                    if (itemSpec.Photo && assets.Count > 0)
                    {
                        var asset = assets[photoIndex++ % assets.Count];
                        await using var content = new MemoryStream(asset);
                        var url = await photoStorage.SaveAsync(lot.Id, content, ".jpg",
                            cancellationToken);
                        item.SetPhoto(url, DateTime.UtcNow);
                    }
                    items.Add(item);
                }
            }

            // Via DbSet/AddRange: categoria/item novos com Id já
            // preenchido adicionados só pela navegação virariam Modified.
            db.MenuCategories.AddRange(categories);
            db.MenuItems.AddRange(items);
            menusCreated++;
            itemsCreated += items.Count;
        }

        if (menusCreated > 0)
            await db.SaveChangesAsync(cancellationToken);
        return (menusCreated, itemsCreated);
    }


    /// <summary>
    /// Agenda de verdade de exemplo no primeiro estúdio de beleza
    /// ("Estúdio Beleza Serena Exemplo"): duas profissionais fictícias
    /// — Marina (atende todos os serviços, jornada seg–sex 09:00–18:00
    /// e sábado 09:00–13:00, domingo fechado; a interseção com o
    /// funcionamento 09:00–19:00/09:00–17:00 mostra a grade de
    /// verdade) e Juliana (só unhas e sobrancelhas, sem jornada
    /// própria = segue o local) — e a agenda ligada com confirmação
    /// automática, passo 30 e antecedência 60. A conta demo já é
    /// multi, então a trava Pro não barra a demonstração.
    /// Idempotente: só cria onde o estúdio ainda não tiver
    /// profissional nenhum; rodar de novo não duplica nem religa
    /// agenda que o dono desligou. Serviços de exemplo que já
    /// existiam de seed anterior (duração padrão 30 da migration)
    /// ganham a duração do roteiro só nesta primeira montagem.
    /// Nenhum agendamento fictício nem aviso é gerado.
    /// </summary>
    private async Task<int> SeedDemoStudioBookingAsync(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        CancellationToken cancellationToken)
    {
        var target = demoLots
            .FirstOrDefault(d => d.Spec.Type == PlaceType.BeautyStudio).Lot;
        if (target is null)
            return 0;
        var alreadyHasProfessional = await db.StudioProfessionals.AnyAsync(
            p => p.ParkingLotId == target.Id, cancellationToken);
        if (alreadyHasProfessional)
            return 0;

        var now = DateTime.UtcNow;
        var items = await db.MenuItems
            .Where(i => i.ParkingLotId == target.Id)
            .ToListAsync(cancellationToken);

        // Durações do roteiro para serviço que veio de seed anterior
        // (ainda no padrão 30 da migration).
        var knownDurations = new Dictionary<string, int>
        {
            ["Corte feminino"] = 60,
            ["Escova modelada"] = 45,
            ["Coloração completa"] = 120,
            ["Hidratação profunda"] = 60,
            ["Manicure"] = 45,
            ["Pedicure"] = 60,
            ["Manicure + pedicure"] = 90,
            ["Design com henna"] = 45,
            ["Extensão de cílios"] = 120,
        };
        foreach (var item in items)
        {
            if (item.DurationMinutes == MenuItem.DefaultDurationMinutes
                && knownDurations.TryGetValue(item.Name, out var duration)
                && duration != MenuItem.DefaultDurationMinutes)
                item.SetDurationMinutes(duration, now);
        }

        var marina = StudioProfessional.Create(
            target.Id, "Marina Exemplo", isActive: true, sortOrder: 0, now);
        var juliana = StudioProfessional.Create(
            target.Id, "Juliana Exemplo", isActive: true, sortOrder: 1, now);
        // Via DbSet: profissional/vínculo/jornada novos com Id já
        // preenchido adicionados só pela navegação virariam Modified.
        db.StudioProfessionals.AddRange(marina, juliana);

        // Juliana atende só unhas e sobrancelhas (se os serviços de
        // exemplo existirem; cardápio editado sem eles = atende tudo,
        // sem vínculo quebrado).
        var julianaServices = items
            .Where(i => i.Name is "Manicure" or "Pedicure"
                or "Manicure + pedicure" or "Design de sobrancelhas"
                or "Design com henna")
            .ToList();
        foreach (var service in julianaServices)
        {
            var link = new StudioProfessionalService(juliana.Id, service.Id);
            juliana.Services.Add(link);
            db.StudioProfessionalServices.Add(link);
        }

        // Jornada da Marina: seg–sex 09:00–18:00, sábado 09:00–13:00,
        // domingo fechado.
        var workingHours = new List<StudioProfessionalWorkingHour>
        {
            StudioProfessionalWorkingHour.Create(marina.Id, DayOfWeek.Sunday,
                null, null, isClosed: true, is24Hours: false),
            StudioProfessionalWorkingHour.Create(marina.Id, DayOfWeek.Saturday,
                new TimeOnly(9, 0), new TimeOnly(13, 0),
                isClosed: false, is24Hours: false),
        };
        foreach (var day in new[]
                 {
                     DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
                     DayOfWeek.Thursday, DayOfWeek.Friday,
                 })
        {
            workingHours.Add(StudioProfessionalWorkingHour.Create(
                marina.Id, day, new TimeOnly(9, 0), new TimeOnly(18, 0),
                isClosed: false, is24Hours: false));
        }
        foreach (var hour in workingHours)
            marina.WorkingHours.Add(hour);
        db.StudioProfessionalWorkingHours.AddRange(workingHours);

        // Agenda ligada + confirmação automática (reservas já ligadas
        // pelo seed de reservas; garante aqui também, sem mexer na
        // capacidade que já estiver configurada).
        if (!target.ReservationsEnabled)
            target.SetReservationSettings(enabled: true,
                target.ReservationCapacity);
        target.SetStudioBookingSettings(enabled: true, autoConfirm: true,
            ParkingLot.DefaultStudioSlotStepMinutes,
            ParkingLot.DefaultStudioMinLeadMinutes);

        await db.SaveChangesAsync(cancellationToken);
        return 2;
    }

    /// <summary>
    /// Comanda digital de exemplo no primeiro quiosque: configuração
    /// ligada no modo both, código conhecido
    /// (<see cref="DemoMenuOrderCode"/>, só Development — o banco
    /// guarda o hash, como no fluxo real), 4 mesas ("Mesa 1".."Mesa
    /// 4") com token de QR aleatório (o token em claro não é exibido:
    /// para testar o QR, o dono demo regenera o token na tela e usa o
    /// link novo; para testar rápido, o código conhecido basta), Pix
    /// manual fictício optional (<see cref="DemoPixKey"/>, domínio
    /// .local que não recebe de verdade), um item com grupo
    /// obrigatório "Tamanho" + "Adicionais" e outro com estoque
    /// finito (12). A conta demo já é multi, então a trava Pro não
    /// barra. Idempotente por guarda: mesas só onde não há nenhuma,
    /// Pix só onde não há chave, grupos só onde o item não tem
    /// nenhum, estoque só onde continua ilimitado — rodar de novo não
    /// duplica nem sobrescreve edição do dono demo. Nenhum pedido
    /// fictício nem aviso.
    /// </summary>
    private async Task<int> SeedDemoMenuOrderingAsync(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        CancellationToken cancellationToken)
    {
        var target = demoLots
            .FirstOrDefault(d => d.Spec.Type == PlaceType.BeachKiosk).Lot;
        if (target is null)
            return 0;
        var now = DateTime.UtcNow;
        var settings = await db.MenuOrderSettings.FirstOrDefaultAsync(
            s => s.ParkingLotId == target.Id, cancellationToken);
        if (settings is null)
        {
            settings = MenuOrderSettings.Create(target.Id, now);
            db.MenuOrderSettings.Add(settings);
        }

        var tablesCreated = 0;
        var alreadyHasTable = await db.MenuOrderTables.AnyAsync(
            t => t.ParkingLotId == target.Id, cancellationToken);
        if (!alreadyHasTable)
        {
            settings.Update(enabled: true, MenuOrderValidationModes.Both,
                codeValidHours: null, now);
            settings.SetCode(
                MenuOrderService.HashCode(target.Id, DemoMenuOrderCode), now);

            var tables = new List<MenuOrderTable>();
            for (var number = 1; number <= 4; number++)
            {
                var token = Convert.ToBase64String(
                        RandomNumberGenerator.GetBytes(32))
                    .TrimEnd('=').Replace('+', '-').Replace('/', '_');
                tables.Add(MenuOrderTable.Create(target.Id, $"Mesa {number}",
                    MenuOrderService.HashToken(token), now));
            }
            // Via DbSet: mesa nova com Id já preenchido adicionada só pela
            // navegação viraria Modified (lição dos horários).
            db.MenuOrderTables.AddRange(tables);
            tablesCreated = tables.Count;
        }

        // Pix fictício de exemplo (optional), só onde ainda não há
        // chave nenhuma: rodar de novo não troca chave que o dono
        // demo já configurou nem religa Pix desligado com chave salva.
        if (settings.PixKey is null
            && settings.PixMode == MenuOrderPixModes.Off)
            settings.UpdatePix(MenuOrderPixModes.Optional, DemoPixKey,
                "Quiosque Exemplo Mare", "Santos", now);

        // Adicionais + estoque de exemplo no cardápio do quiosque:
        // primeiro item com preço ganha "Tamanho" obrigatório
        // (P incluso, M/G somam) e "Adicionais" opcional; o segundo
        // ganha estoque finito. Guardas por item: só onde ainda não
        // há grupo nenhum / estoque continua ilimitado.
        var pricedItems = await db.MenuItems
            .Where(i => i.ParkingLotId == target.Id && i.Price > 0)
            .OrderBy(i => i.CreatedAtUtc).ThenBy(i => i.Id)
            .Take(2)
            .ToListAsync(cancellationToken);
        if (pricedItems.Count > 0)
        {
            var withOptions = pricedItems[0];
            var hasGroups = await db.MenuItemOptionGroups.AnyAsync(
                g => g.MenuItemId == withOptions.Id, cancellationToken);
            if (!hasGroups)
            {
                var size = MenuItemOptionGroup.Create(withOptions.Id,
                    "Tamanho", required: true, minSelections: 1,
                    maxSelections: 1, sortOrder: 0, now);
                var extras = MenuItemOptionGroup.Create(withOptions.Id,
                    "Adicionais", required: false, minSelections: 0,
                    maxSelections: 3, sortOrder: 1, now);
                db.MenuItemOptionGroups.AddRange(size, extras);
                db.MenuItemOptions.AddRange(
                    MenuItemOption.Create(size.Id, "P", 0m, true, 0, now),
                    MenuItemOption.Create(size.Id, "M", 8m, true, 1, now),
                    MenuItemOption.Create(size.Id, "G", 15m, true, 2, now),
                    MenuItemOption.Create(extras.Id, "Bacon", 6m, true, 0, now),
                    MenuItemOption.Create(extras.Id, "Queijo extra", 5m, true, 1, now),
                    MenuItemOption.Create(extras.Id, "Ovo", 3m, true, 2, now));
            }
        }
        if (pricedItems.Count > 1 && pricedItems[1].StockQuantity is null)
            pricedItems[1].SetStockQuantity(12, now);

        await db.SaveChangesAsync(cancellationToken);
        return tablesCreated;
    }

    /// <summary>Imagens de exemplo embutidas no assembly, em ordem de nome.</summary>
    private static List<byte[]> LoadSeedPhotoAssets()
    {
        var assembly = typeof(DemoDataSeeder).Assembly;
        var names = assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Data.Seed.Assets.", StringComparison.Ordinal)
                           && name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        var assets = new List<byte[]>();
        foreach (var name in names)
        {
            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
                continue;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            assets.Add(buffer.ToArray());
        }
        return assets;
    }

    /// <summary>
    /// Eventos fictícios dos últimos 30 dias para os exemplos dados, com
    /// funil coerente (impressões &gt; detalhes &gt; cliques): fim de
    /// semana mais forte nos bairros de praia, nos quiosques e nos bares
    /// (mais fraco no estacionamento do Centro). É dado de demonstração
    /// para o painel de métricas nascer com vida — o gerador é
    /// determinístico por lote (mesma semente, mesmo histórico), então
    /// gerar só para os lotes novos não muda o histórico dos antigos.
    /// </summary>
    private static List<ParkingLotEvent> GenerateHistoricalEvents(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots,
        IReadOnlySet<Guid> lotsWithPublicCamera)
    {
        var saoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        var todaySp = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, saoPaulo).DateTime);
        var beachNeighborhoods = new HashSet<string>
            { "Gonzaga", "Boqueirão", "Ponta da Praia", "Aparecida", "Embaré", "José Menino" };

        var events = new List<ParkingLotEvent>();
        foreach (var (lot, spec, index) in demoLots)
        {
            var random = new Random(20261224 + index * 7919);
            // Movimento base diário varia por lote (posição/preço fictícios).
            var baseImpressions = 14 + random.Next(0, 30);

            for (var daysAgo = 29; daysAgo >= 0; daysAgo--)
            {
                var date = todaySp.AddDays(-daysAgo);
                var weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                var factor = spec.Type switch
                {
                    // Quiosque vive de fim de semana de praia; bar, da
                    // noite de sexta/sábado (aqui, sábado/domingo).
                    PlaceType.BeachKiosk => weekend ? 2.2 : 1.0,
                    PlaceType.Bar => weekend ? 2.0 : 0.85,
                    PlaceType.Pizzeria => weekend ? 1.8 : 1.0,
                    PlaceType.Cafe => weekend ? 1.3 : 1.1,
                    PlaceType.BeautyStudio => weekend ? 1.2 : 1.0,
                    PlaceType.IceCreamShop => weekend ? 1.9 : 1.0,
                    PlaceType.Bakery => weekend ? 1.4 : 1.15,
                    PlaceType.Perfumery => weekend ? 1.5 : 1.0,
                    _ => weekend
                        ? beachNeighborhoods.Contains(spec.Neighborhood) ? 1.9
                            : spec.Neighborhood == "Centro" ? 0.35 : 0.9
                        : 1.0,
                };
                // Leve tendência de crescimento ao longo do mês.
                factor *= 0.8 + (29 - daysAgo) * 0.012;

                var impressions = Math.Max(0, (int)Math.Round(
                    baseImpressions * factor * (0.65 + random.NextDouble() * 0.7)));
                var detailViews = (int)Math.Round(impressions * (0.22 + random.NextDouble() * 0.18));
                var directions = (int)Math.Round(detailViews * (0.25 + random.NextDouble() * 0.2));
                var whatsApp = (int)Math.Round(detailViews * (0.12 + random.NextDouble() * 0.14));
                var calls = (int)Math.Round(detailViews * (0.04 + random.NextDouble() * 0.06));
                var shares = (int)Math.Round(detailViews * (0.02 + random.NextDouble() * 0.05));
                var favorites = (int)Math.Round(detailViews * (0.03 + random.NextDouble() * 0.06));

                AddEvents(events, lot.Id, spec.Type, ParkingLotEventType.SearchImpression,
                    impressions, date, saoPaulo, random);
                AddEvents(events, lot.Id, spec.Type, ParkingLotEventType.DetailView,
                    detailViews, date, saoPaulo, random);
                AddEvents(events, lot.Id, spec.Type, ParkingLotEventType.DirectionsClick,
                    directions, date, saoPaulo, random);
                AddEvents(events, lot.Id, spec.Type, ParkingLotEventType.WhatsAppClick,
                    whatsApp, date, saoPaulo, random);
                AddEvents(events, lot.Id, spec.Type, ParkingLotEventType.CallClick,
                    calls, date, saoPaulo, random);
                AddEvents(events, lot.Id, spec.Type, ParkingLotEventType.ShareClick,
                    shares, date, saoPaulo, random);
                AddEvents(events, lot.Id, spec.Type, ParkingLotEventType.FavoriteClick,
                    favorites, date, saoPaulo, random);
                // Cardápio/serviços aberto: só quem não é estacionamento
                // tem; parte de
                // quem abriu o detalhe também olha o cardápio.
                if (spec.Type != PlaceType.Parking)
                {
                    var menuViews = (int)Math.Round(
                        detailViews * (0.3 + random.NextDouble() * 0.25));
                    AddEvents(events, lot.Id, spec.Type, ParkingLotEventType.MenuView,
                        menuViews, date, saoPaulo, random);
                }
                // Câmera pública assistida: só onde há câmera pública
                // (a de demonstração ou uma real do dono); parte de quem
                // abriu o detalhe também assiste ao vivo.
                if (lotsWithPublicCamera.Contains(lot.Id))
                {
                    var cameraViews = (int)Math.Round(
                        detailViews * (0.15 + random.NextDouble() * 0.2));
                    AddEvents(events, lot.Id, spec.Type, ParkingLotEventType.CameraView,
                        cameraViews, date, saoPaulo, random);
                }
            }
        }
        return events;
    }

    private static void AddEvents(List<ParkingLotEvent> events, Guid lotId,
        PlaceType placeType, ParkingLotEventType type, int count, DateOnly dateSp,
        TimeZoneInfo saoPaulo, Random random)
    {
        // Janela do dia em que cada tipo recebe movimento: estacionamento
        // em horário comercial/de praia, quiosque de dia, bar e pizzaria
        // à noite, café de manhã/tarde, estúdio em horário comercial e
        // sorveteria da tarde até a noite, padaria desde cedo e
        // perfumaria em horário comercial.
        var (firstHour, hourSpan) = placeType switch
        {
            PlaceType.BeachKiosk => (8, 12),
            PlaceType.Bar => (15, 9),
            PlaceType.Pizzeria => (17, 7),
            PlaceType.Cafe => (7, 12),
            PlaceType.BeautyStudio => (9, 10),
            PlaceType.IceCreamShop => (11, 11),
            PlaceType.Bakery => (6, 13),
            PlaceType.Perfumery => (9, 10),
            _ => (7, 16),
        };
        for (var i = 0; i < count; i++)
        {
            var local = dateSp.ToDateTime(
                new TimeOnly(firstHour + random.Next(0, hourSpan),
                    random.Next(0, 60), random.Next(0, 60)),
                DateTimeKind.Unspecified);
            var utc = TimeZoneInfo.ConvertTimeToUtc(local, saoPaulo);
            events.Add(ParkingLotEvent.Create(lotId, type, utc));
        }
    }


    // ----- Avaliações fictícias dos exemplos -----

    /// <summary>
    /// Avaliações fictícias em português para os exemplos dados: nomes
    /// brasileiros variados, comentários naturais do tipo do local
    /// (elogios e críticas leves), notas coerentes com o perfil de cada
    /// lote (TargetRating da especificação), datas espalhadas nos últimos
    /// ~60 dias e algumas respostas do dono. Determinístico por lote
    /// (mesma semente, mesmo conjunto). O token de cada avaliação seed é
    /// fictício e único — só o hash dele é gravado, como nas reais.
    /// </summary>
    private static List<Review> GenerateDemoReviews(
        IReadOnlyList<(ParkingLot Lot, DemoLot Spec, int Index)> demoLots)
    {
        var reviews = new List<Review>();
        foreach (var (lot, spec, index) in demoLots)
        {
            var random = new Random(20261225 + index * 104729);
            var count = 6 + random.Next(0, 5); // 6–10 por exemplo
            var usedNames = new HashSet<int>();
            var usedComments = new HashSet<int>();

            for (var i = 0; i < count; i++)
            {
                var rating = SampleRating(random, spec.TargetRating);
                var name = Pick(random, ReviewerNames, usedNames);
                var comment = PickComment(random, spec.Type, rating, usedComments);
                var daysAgo = random.Next(0, 60);
                var createdUtc = DateTime.UtcNow.Date
                    .AddDays(-daysAgo)
                    .AddHours(7 + random.Next(0, 15))
                    .AddMinutes(random.Next(0, 60));

                var tokenHash = Convert.ToHexString(SHA256.HashData(
                        Encoding.UTF8.GetBytes($"seed-review-{index}-{i}")))
                    .ToLowerInvariant();
                var review = Review.Create(lot.Id, rating, name, comment, tokenHash,
                    createdUtc);

                // Uma ou outra avaliação "editada" pelo visitante depois.
                if (random.NextDouble() < 0.12)
                    review.UpdateByReviewer(rating, name, comment,
                        createdUtc.AddDays(1 + random.Next(0, 5)));

                // Dono responde parte das avaliações — principalmente as
                // notas baixas, como um dono de verdade faria.
                var responseChance = rating <= 3 ? 0.65 : 0.25;
                if (random.NextDouble() < responseChance)
                {
                    var response = rating <= 3
                        ? OwnerResponsesToCritique[random.Next(OwnerResponsesToCritique.Length)]
                        : OwnerResponsesToPraise[random.Next(OwnerResponsesToPraise.Length)];
                    review.SetOwnerResponse(response,
                        createdUtc.AddDays(1 + random.Next(0, 3))
                            .AddHours(random.Next(0, 10)));
                }

                reviews.Add(review);
            }
        }
        return reviews;
    }

    /// <summary>Nota sorteada em volta da média alvo do lote (1–5, com cauda realista).</summary>
    private static int SampleRating(Random random, double targetAverage)
    {
        // Desvio triangular em torno do alvo: a maioria perto da média,
        // algumas notas bem acima/abaixo.
        var deviation = (random.NextDouble() + random.NextDouble() - 1) * 1.6;
        return Math.Clamp((int)Math.Round(targetAverage + deviation), 1, 5);
    }

    private static string Pick(Random random, string[] pool, HashSet<int> used)
    {
        int index;
        do { index = random.Next(pool.Length); } while (!used.Add(index));
        return pool[index];
    }

    private static string? PickComment(Random random, PlaceType type, int rating,
        HashSet<int> used)
    {
        // Nem toda avaliação tem comentário — só nota, como na vida real.
        if (random.NextDouble() < 0.18)
            return null;
        var pool = (type, rating) switch
        {
            (PlaceType.BeachKiosk, 5) => KioskFiveStarComments,
            (PlaceType.BeachKiosk, 4) => KioskFourStarComments,
            (PlaceType.BeachKiosk, 3) => KioskThreeStarComments,
            (PlaceType.BeachKiosk, _) => KioskLowStarComments,
            (PlaceType.Bar, 5) => BarFiveStarComments,
            (PlaceType.Bar, 4) => BarFourStarComments,
            (PlaceType.Bar, 3) => BarThreeStarComments,
            (PlaceType.Bar, _) => BarLowStarComments,
            (PlaceType.Pizzeria, 5) => PizzeriaFiveStarComments,
            (PlaceType.Pizzeria, 4) => PizzeriaFourStarComments,
            (PlaceType.Pizzeria, 3) => PizzeriaThreeStarComments,
            (PlaceType.Pizzeria, _) => PizzeriaLowStarComments,
            (PlaceType.Cafe, 5) => CafeFiveStarComments,
            (PlaceType.Cafe, 4) => CafeFourStarComments,
            (PlaceType.Cafe, 3) => CafeThreeStarComments,
            (PlaceType.Cafe, _) => CafeLowStarComments,
            (PlaceType.BeautyStudio, 5) => BeautyFiveStarComments,
            (PlaceType.BeautyStudio, 4) => BeautyFourStarComments,
            (PlaceType.BeautyStudio, 3) => BeautyThreeStarComments,
            (PlaceType.BeautyStudio, _) => BeautyLowStarComments,
            (PlaceType.IceCreamShop, 5) => IceCreamFiveStarComments,
            (PlaceType.IceCreamShop, 4) => IceCreamFourStarComments,
            (PlaceType.IceCreamShop, 3) => IceCreamThreeStarComments,
            (PlaceType.IceCreamShop, _) => IceCreamLowStarComments,
            (PlaceType.Bakery, 5) => BakeryFiveStarComments,
            (PlaceType.Bakery, 4) => BakeryFourStarComments,
            (PlaceType.Bakery, 3) => BakeryThreeStarComments,
            (PlaceType.Bakery, _) => BakeryLowStarComments,
            (PlaceType.Perfumery, 5) => PerfumeryFiveStarComments,
            (PlaceType.Perfumery, 4) => PerfumeryFourStarComments,
            (PlaceType.Perfumery, 3) => PerfumeryThreeStarComments,
            (PlaceType.Perfumery, _) => PerfumeryLowStarComments,
            (_, 5) => FiveStarComments,
            (_, 4) => FourStarComments,
            (_, 3) => ThreeStarComments,
            _ => LowStarComments,
        };
        // used guarda índices do pool da nota; pools diferentes podem
        // repetir índice sem repetir texto.
        var key = rating * 1000;
        int index;
        var attempts = 0;
        do { index = random.Next(pool.Length); attempts++; }
        while (!used.Add(key + index) && attempts < 10);
        return pool[index];
    }

    private static readonly string[] ReviewerNames =
    [
        "Mariana S.", "Carlos Eduardo", "Fernanda L.", "Roberto A.", "Juliana P.",
        "Marcos V.", "Ana Beatriz", "Paulo H.", "Camila R.", "Diego F.",
        "Patrícia M.", "Lucas T.", "Renata C.", "Felipe G.", "Aline D.",
        "Bruno K.", "Tatiane O.", "Rafael N.", "Vanessa B.", "André L.",
        "Priscila F.", "Gustavo M.", "Larissa A.", "Thiago R.", "Débora S.",
        "Vinícius P.", "Carla M.", "Rodrigo T.", "Beatriz F.", "Eduardo C.",
    ];

    private static readonly string[] FiveStarComments =
    [
        "Melhor estacionamento da região, vagas largas e equipe muito atenciosa.",
        "Deixo o carro todo fim de semana e nunca tive problema. Recomendo!",
        "Coberto, limpo e com preço justo. Virou meu estacionamento oficial na praia.",
        "Atendimento rápido na entrada e na saída, mesmo em dia de movimento.",
        "Segurança nota dez, câmeras por todo lado e manobrista cuidadoso.",
        "Perto de tudo e sempre tem vaga. O pagamento por Pix agiliza demais.",
        "Estrutura muito boa, banheiro limpo e funcionários educados.",
        "Preço honesto pelo que oferece. Já indiquei para vários amigos.",
        "Entrada e saída bem sinalizadas, sem aquela confusão de outros lugares.",
        "Uso há meses para trabalhar e nunca fiquei na mão.",
    ];

    private static readonly string[] FourStarComments =
    [
        "Bom estacionamento, só achei a diária um pouco salgada no feriado.",
        "Vagas boas e equipe atenciosa. Nos sábados enche rápido, chegue cedo.",
        "Gostei bastante, só a saída poderia ser mais rápida no horário de pico.",
        "Limpo e organizado. Faltou só um carregador para carro elétrico.",
        "Preço justo e boa localização. Voltarei com certeza.",
        "Atendimento cordial. Algumas vagas são um pouco apertadas para SUV.",
        "Funciona muito bem, aceita Pix e cartão. Recomendo.",
        "Boa opção perto da praia, só o acesso pela rua lateral confunde um pouco.",
    ];

    private static readonly string[] ThreeStarComments =
    [
        "Cumpre o básico, mas em dia de praia lota e a fila demora.",
        "Preço ok, porém algumas vagas são bem apertadas.",
        "Atendimento razoável. Achei o piso escorregadio em dia de chuva.",
        "Não é ruim, mas já foi melhor. Falta sinalização interna.",
        "Localização boa, estrutura simples. Pelo preço, esperava um pouco mais.",
        "Demorou para liberar meu carro na saída, mas no geral foi ok.",
    ];

    private static readonly string[] LowStarComments =
    [
        "Cheguei e estava lotado, mesmo constando vaga livre no aplicativo.",
        "Vagas muito apertadas, quase não consegui abrir a porta do carro.",
        "Atendimento demorado e preço acima da média da região.",
        "Fila enorme para sair no domingo. Precisam organizar melhor.",
        "Achei caro pelo que oferece, estrutura bem simples.",
    ];

    private static readonly string[] KioskFiveStarComments =
    [
        "Pé na areia, porção caprichada e atendimento rápido mesmo com a praia cheia.",
        "Melhor quiosque desse trecho da orla. Guarda-sol montado na hora e banheiro limpo.",
        "Caipirinha muito bem feita e preço justo para a beira da praia.",
        "Equipe atenciosa com as crianças e porções que chegam quentinhas.",
        "Virou nosso ponto oficial de fim de semana. Chuveiro e serviço de praia nota dez.",
        "Comida fresca, cerveja gelada e sombra boa. Não precisa de mais nada.",
    ];

    private static readonly string[] KioskFourStarComments =
    [
        "Muito bom, só no sábado o pedido demora um pouco mais. Vale a espera.",
        "Porções generosas e atendimento cordial. Achei o aluguel da cadeira um pouco caro.",
        "Ótimo para passar o dia, com chuveiro e banheiro limpos. Faltou só mais sombra.",
        "Comida gostosa e preço dentro do esperado para a orla.",
        "Atendimento rápido e ambiente familiar. Voltarei com certeza.",
    ];

    private static readonly string[] KioskThreeStarComments =
    [
        "Cumpre o básico, mas em dia de praia cheia o atendimento fica lento.",
        "Preço ok, porém a porção veio menor do que eu esperava.",
        "Lugar agradável, só achei as mesas muito juntas umas das outras.",
        "Não é ruim, mas já foi melhor. O banheiro precisava de mais limpeza.",
    ];

    private static readonly string[] KioskLowStarComments =
    [
        "Demorou quase uma hora para o pedido chegar num domingo comum.",
        "Preço bem acima dos quiosques vizinhos pelo que entrega.",
        "Atendimento confuso, trocaram nosso pedido duas vezes.",
        "Guarda-sol quebrado e ninguém para trocar. Decepcionante.",
    ];

    private static readonly string[] BarFiveStarComments =
    [
        "Chope gelado, música boa e atendimento que lembra seu nome. Melhor bar do bairro.",
        "Petiscos excelentes e preço justo. A área externa é perfeita no fim de tarde.",
        "Ambiente gostoso, som na altura certa para conversar e equipe muito atenciosa.",
        "Virou nosso bar oficial de sexta. Drinks bem feitos e porções caprichadas.",
        "Estrutura muito boa, banheiro limpo e conta sem surpresa. Recomendo demais.",
        "Música ao vivo de qualidade sem cobrar couver absurdo. Nota dez.",
    ];

    private static readonly string[] BarFourStarComments =
    [
        "Bar muito bom, só enche rápido no sábado — chegue cedo para pegar mesa.",
        "Chope gelado e petiscos bons. Achei os drinks um pouco caros.",
        "Ambiente agradável e atendimento cordial. Faltou uma opção vegana no cardápio.",
        "Ótima opção no bairro, aceita Pix e cartão. Voltarei com certeza.",
        "Música boa e área externa gostosa. O som poderia baixar um pouco depois das 22h.",
    ];

    private static readonly string[] BarThreeStarComments =
    [
        "Cumpre o básico, mas em dia de jogo fica impossível pedir no balcão.",
        "Preço ok, porém as porções são pequenas para dividir.",
        "Atendimento razoável. Achei o ambiente um pouco escuro demais.",
        "Não é ruim, mas já foi melhor. Falta variedade de cervejas.",
    ];

    private static readonly string[] BarLowStarComments =
    [
        "Esperamos 40 minutos por duas cervejas com o bar nem tão cheio.",
        "Conta veio com itens que não pedimos. Precisam organizar melhor.",
        "Som alto demais, não dava para conversar na mesa.",
        "Preço de bar badalado com atendimento bem abaixo do esperado.",
    ];


    private static readonly string[] PizzeriaFiveStarComments =
    [
        "Massa leve, borda crocante e forno a lenha de verdade. Melhor pizza do bairro.",
        "Rodízio farto e atendimento rápido, pizza chegando quentinha sem parar.",
        "Delivery chegou antes do prazo e a pizza veio perfeita. Virou a oficial de casa.",
        "Ambiente gostoso para ir com a família e preço justo pelo tamanho da pizza.",
    ];

    private static readonly string[] PizzeriaFourStarComments =
    [
        "Pizza muito boa, só no sábado o delivery demora um pouco mais.",
        "Massa saborosa e recheio caprichado. Achei a borda recheada um pouco cara.",
        "Rodízio vale a pena, principalmente durante a semana.",
    ];

    private static readonly string[] PizzeriaThreeStarComments =
    [
        "Cumpre o básico, mas a pizza chegou morna no delivery.",
        "Preço ok, porém o salão fica bem cheio e barulhento no fim de semana.",
    ];

    private static readonly string[] PizzeriaLowStarComments =
    [
        "Esperamos quase uma hora pela pizza com o salão nem tão cheio.",
        "Massa borrachuda e pouco recheio pelo preço cobrado.",
    ];

    private static readonly string[] CafeFiveStarComments =
    [
        "Café especial muito bem tirado e lugar perfeito para trabalhar com o notebook.",
        "Atendimento atencioso, wifi rápido e bolo de cenoura maravilhoso.",
        "Virou meu escritório fora de casa: tomadas, silêncio e café ótimo.",
        "Pet friendly de verdade, trouxeram água para meu cachorro sem eu pedir.",
    ];

    private static readonly string[] CafeFourStarComments =
    [
        "Café muito bom, só enche no horário do brunch de sábado.",
        "Ambiente agradável e preço justo. Faltou uma opção de leite vegetal.",
        "Ótimo para trabalhar, mas as mesas perto da tomada são disputadas.",
    ];

    private static readonly string[] CafeThreeStarComments =
    [
        "Café ok, mas o wifi caiu duas vezes enquanto eu trabalhava.",
        "Lugar bonito, porém o atendimento é lento no pico da manhã.",
    ];

    private static readonly string[] CafeLowStarComments =
    [
        "Café morno e pão de queijo duro. Esperava mais pelo preço.",
        "Barulho alto demais para quem quer trabalhar ou conversar.",
    ];

    private static readonly string[] BeautyFiveStarComments =
    [
        "Atendimento pontual, agendamento online fácil e resultado impecável.",
        "Melhor manicure que já fiz: capricho, higiene e preço justo.",
        "Equipe atenciosa do começo ao fim. Saí me sentindo outra pessoa.",
        "Estacionamento no local facilita demais. Virou meu estúdio oficial.",
    ];

    private static readonly string[] BeautyFourStarComments =
    [
        "Serviço muito bom, só os horários de sábado esgotam rápido.",
        "Gostei bastante do corte. Achei a hidratação um pouco cara.",
        "Atendimento cordial e ambiente limpo. Voltarei com certeza.",
    ];

    private static readonly string[] BeautyThreeStarComments =
    [
        "Resultado ok, mas atrasaram meu horário em quase meia hora.",
        "Preço justo, porém o espaço de espera é bem pequeno.",
    ];

    private static readonly string[] BeautyLowStarComments =
    [
        "Agendei online e ao chegar disseram que não havia horário.",
        "Esmalte descascou no dia seguinte. Decepcionante.",
    ];

    private static readonly string[] IceCreamFiveStarComments =
    [
        "Self-service caprichado, sabores cremosos e preço por peso justo. Melhor sorvete do bairro.",
        "Açaí batido na hora, do jeito que eu gosto, e atendimento rápido mesmo no domingo.",
        "Gelato artesanal de verdade, dá para sentir a fruta. Virou parada obrigatória pós-praia.",
        "Espaço gostoso para ir com as crianças e área externa pet friendly. Nota dez.",
    ];

    private static readonly string[] IceCreamFourStarComments =
    [
        "Sorvete muito bom, só a fila do self-service anda devagar no sábado à tarde.",
        "Açaí ótimo e preço justo. Faltou um sabor sem lactose no dia que fui.",
        "Ambiente agradável e sabores variados. A casquinha poderia ser mais crocante.",
    ];

    private static readonly string[] IceCreamThreeStarComments =
    [
        "Cumpre o básico, mas alguns sabores estavam com gelo demais.",
        "Preço ok, porém o pote do delivery chegou meio derretido.",
    ];

    private static readonly string[] IceCreamLowStarComments =
    [
        "Esperamos 20 minutos na fila com a loja nem tão cheia.",
        "Sorvete sem graça e preço acima das sorveterias vizinhas.",
    ];

    private static readonly string[] BakeryFiveStarComments =
    [
        "Pão francês saindo do forno toda hora e café da manhã caprichado. Melhor padaria do bairro.",
        "Encomendei o bolo de aniversário e ficou perfeito, massa fofinha e entrega no horário.",
        "Pão de fermentação natural de verdade, casca crocante. Virou parada diária antes do trabalho.",
        "Atendimento rápido mesmo no pico da manhã e salgados sempre fresquinhos. Nota dez.",
    ];

    private static readonly string[] BakeryFourStarComments =
    [
        "Pães ótimos e preço justo, só a fila do café da manhã anda devagar no sábado.",
        "Bolo de cenoura maravilhoso. Faltou opção sem glúten no dia que fui.",
        "Ambiente agradável para tomar café, mas as mesas externas são poucas.",
    ];

    private static readonly string[] BakeryThreeStarComments =
    [
        "Cumpre o básico, mas no fim da tarde quase não sobra pão francês.",
        "Preço ok, porém o café coado veio morno duas vezes.",
    ];

    private static readonly string[] BakeryLowStarComments =
    [
        "Encomenda atrasou quase uma hora e ninguém avisou. Decepcionante.",
        "Pão dormido vendido como fresco no domingo de manhã.",
    ];

    private static readonly string[] PerfumeryFiveStarComments =
    [
        "Atendimento impecável: testei várias fragrâncias com amostras e saí com o perfume perfeito.",
        "Kit presente lindo, embalagem caprichada e preço justo. Minha perfumaria oficial do bairro.",
        "Encomendei um perfume difícil de achar e chegou no prazo combinado. Recomendo demais.",
        "Loja cheirosa, equipe que entende de fragrância e não empurra produto. Nota dez.",
    ];

    private static readonly string[] PerfumeryFourStarComments =
    [
        "Perfumes ótimos e amostras generosas, só achei os kits um pouco caros.",
        "Atendimento cordial e boa variedade. No sábado a loja enche um pouco.",
        "Comprei um presente com embalagem linda. Faltou só a miniatura que eu queria.",
    ];

    private static readonly string[] PerfumeryThreeStarComments =
    [
        "Cumpre o básico, mas o perfume que eu procurava estava esgotado.",
        "Preço ok, porém a variedade de fragrâncias importadas é pequena.",
    ];

    private static readonly string[] PerfumeryLowStarComments =
    [
        "Encomenda atrasou e ninguém avisou. Decepcionante.",
        "Tester vazio e atendimento sem paciência para mostrar opções.",
    ];

    private static readonly string[] OwnerResponsesToPraise =
    [
        "Obrigado pela avaliação! Esperamos você de volta em breve.",
        "Ficamos felizes com o retorno, obrigado pela preferência!",
        "Muito obrigado! É esse padrão que a gente busca manter todos os dias.",
    ];

    private static readonly string[] OwnerResponsesToCritique =
    [
        "Obrigado pelo retorno e desculpe o transtorno. Já reforçamos a equipe nos horários de pico.",
        "Sentimos muito pela experiência. Estamos ajustando a operação para não se repetir.",
        "Obrigado por avisar — vamos revisar esse ponto com a equipe ainda esta semana.",
        "Desculpe a demora. Em dias de grande movimento a saída pode levar mais tempo, mas estamos trabalhando nisso.",
    ];

    private static string Key(PlaceType type, string name, string? neighborhood) =>
        $"{type}|{name.Trim().ToLowerInvariant()}|{neighborhood?.Trim().ToLowerInvariant()}";

    // ----- Horários de exemplo -----

    private static OpeningHour Day(Guid lotId, DayOfWeek day, string opens, string closes) =>
        OpeningHour.Create(lotId, day, TimeOnly.Parse(opens), TimeOnly.Parse(closes),
            isClosed: false, is24Hours: false);

    private static OpeningHour Closed(Guid lotId, DayOfWeek day) =>
        OpeningHour.Create(lotId, day, null, null, isClosed: true, is24Hours: false);

    private static OpeningHour AllDay(Guid lotId, DayOfWeek day) =>
        OpeningHour.Create(lotId, day, null, null, isClosed: false, is24Hours: true);

    /// <summary>Segunda a sexta num horário, sábado em outro (ou fechado), domingo fechado ou em horário próprio.</summary>
    private static Func<Guid, List<OpeningHour>> Commercial(
        string weekdayOpens, string weekdayCloses,
        (string Opens, string Closes)? saturday,
        (string Opens, string Closes)? sunday = null) =>
        lotId =>
        [
            sunday is { } sun ? Day(lotId, DayOfWeek.Sunday, sun.Opens, sun.Closes) : Closed(lotId, DayOfWeek.Sunday),
            Day(lotId, DayOfWeek.Monday, weekdayOpens, weekdayCloses),
            Day(lotId, DayOfWeek.Tuesday, weekdayOpens, weekdayCloses),
            Day(lotId, DayOfWeek.Wednesday, weekdayOpens, weekdayCloses),
            Day(lotId, DayOfWeek.Thursday, weekdayOpens, weekdayCloses),
            Day(lotId, DayOfWeek.Friday, weekdayOpens, weekdayCloses),
            saturday is { } sat ? Day(lotId, DayOfWeek.Saturday, sat.Opens, sat.Closes) : Closed(lotId, DayOfWeek.Saturday),
        ];

    /// <summary>Mesmo horário todos os dias (inclusive virada de madrugada, ex.: 16:00–02:00).</summary>
    private static Func<Guid, List<OpeningHour>> EveryDay(string opens, string closes) =>
        lotId => Enum.GetValues<DayOfWeek>().Select(day => Day(lotId, day, opens, closes)).ToList();

    private static Func<Guid, List<OpeningHour>> Open24Hours() =>
        lotId => Enum.GetValues<DayOfWeek>().Select(day => AllDay(lotId, day)).ToList();

    // ----- Os 36 exemplos (nomes, números e vagas fictícios) -----
    // Os 12 estacionamentos vêm primeiro, na mesma ordem de sempre: o
    // índice alimenta as sementes determinísticas de métricas/avaliações,
    // então lote antigo regenerado do zero gera o mesmo histórico. Os
    // quiosques (orla/bairros de praia), bares, pizzarias, cafés,
    // estúdios de beleza, sorveterias, padarias e perfumarias entram
    // depois, nessa ordem.
    // Descrição/etiquetas dos estacionamentos só nascem em seed
    // novo — lote antigo já existente não é alterado.

    private record DemoLot(
        PlaceType Type,
        string Name, string Address, string Neighborhood,
        double Latitude, double Longitude,
        decimal FirstHour, decimal AdditionalHour, decimal? DailyRate, decimal? MonthlyRate,
        int TotalSpots, int AvailableSpots,
        Func<Guid, List<OpeningHour>>? Hours,
        Amenities Amenities,
        string Description, int? PriceLevel, LiveStatus LiveStatus,
        string[] Tags, double TargetRating);

    private static readonly DemoLot[] DemoLots =
    [
        // ----- Estacionamentos -----
        new(PlaceType.Parking,
            "Estacionamento Maré Alta", "Av. Ana Costa, 412 - Gonzaga, Santos/SP", "Gonzaga",
            -23.9678, -46.3312, 16m, 8m, 65m, 380m, 42, 18,
            Commercial("07:00", "22:00", ("08:00", "20:00"), ("08:00", "14:00")),
            Amenities.Covered | Amenities.Cameras | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Estacionamento coberto a duas quadras da praia do Gonzaga, com vagas largas e equipe no local o dia todo.",
            null, LiveStatus.Unknown,
            ["coberto", "perto da praia", "mensalista"], 4.6),
        new(PlaceType.Parking,
            "Estacionamento Praia Center Exemplo", "Av. Marechal Floriano Peixoto, 188 - Gonzaga, Santos/SP", "Gonzaga",
            -23.9665, -46.3348, 18m, 9m, 75m, null, 60, 0,
            Open24Hours(),
            Amenities.Covered | Amenities.Cameras | Amenities.Valet | Amenities.EvCharging | Amenities.Pix | Amenities.CreditCard,
            "Garagem 24 horas no coração do Gonzaga, com manobrista e carregador para carro elétrico.",
            null, LiveStatus.Unknown,
            ["24 horas", "manobrista", "carro elétrico"], 4.3),
        new(PlaceType.Parking,
            "Estacionamento Boqueirão Sul", "Av. Epitácio Pessoa, 640 - Boqueirão, Santos/SP", "Boqueirão",
            -23.9752, -46.3225, 14m, 7m, 55m, 320m, 35, 3,
            Commercial("07:00", "23:00", ("07:00", "23:00")),
            Amenities.Cameras | Amenities.Motorcycles | Amenities.Pix,
            "Pátio amplo no Boqueirão, aceita moto e fica a poucos minutos da orla.",
            null, LiveStatus.Unknown,
            ["aceita moto", "perto da praia"], 4.0),
        new(PlaceType.Parking,
            "Estacionamento Praça Mauá Exemplo", "Praça Mauá, 25 - Centro, Santos/SP", "Centro",
            -23.9352, -46.3283, 12m, 6m, 45m, 280m, 80, 37,
            Commercial("06:30", "20:00", ("07:00", "14:00")),
            Amenities.Covered | Amenities.Cameras | Amenities.Pix | Amenities.CreditCard,
            "Garagem coberta no Centro histórico, prática para quem trabalha ou resolve coisas na região da Praça Mauá.",
            null, LiveStatus.Unknown,
            ["coberto", "centro", "mensalista"], 4.2),
        new(PlaceType.Parking,
            "Estacionamento Quinze Exemplo", "Rua XV de Novembro, 310 - Centro, Santos/SP", "Centro",
            -23.9364, -46.3301, 10m, 5m, null, 240m, 25, 0,
            Commercial("07:00", "19:00", null),
            Amenities.Pix,
            "Estacionamento simples e barato no Centro, bom para paradas rápidas em horário comercial.",
            null, LiveStatus.Unknown,
            ["barato", "centro"], 3.4),
        new(PlaceType.Parking,
            "Estacionamento Vila Mathias 24h", "Av. Senador Feijó, 520 - Vila Mathias, Santos/SP", "Vila Mathias",
            -23.9528, -46.3331, 13m, 6m, 50m, 300m, 50, 22,
            Open24Hours(),
            Amenities.Covered | Amenities.Cameras | Amenities.Motorcycles | Amenities.EvCharging | Amenities.Pix | Amenities.CreditCard,
            "Aberto 24 horas na Vila Mathias, com câmeras, vagas para moto e carregador elétrico.",
            null, LiveStatus.Unknown,
            ["24 horas", "coberto", "aceita moto"], 4.5),
        new(PlaceType.Parking,
            "Estacionamento Encruzilhada Exemplo", "Av. Conselheiro Nébias, 705 - Encruzilhada, Santos/SP", "Encruzilhada",
            -23.9458, -46.3204, 11m, 5m, 42m, null, 30, 11,
            Commercial("07:30", "21:30", ("07:30", "21:30"), ("08:00", "13:00")),
            Amenities.Cameras | Amenities.Pix | Amenities.CreditCard,
            "Pátio monitorado na Encruzilhada, com diária em conta para quem passa o dia na região.",
            null, LiveStatus.Unknown,
            ["diária barata", "monitorado"], 4.1),
        new(PlaceType.Parking,
            "Estacionamento Ponta da Praia Exemplo", "Av. Rei Alberto I, 290 - Ponta da Praia, Santos/SP", "Ponta da Praia",
            -23.9861, -46.2982, 15m, 7m, 60m, 350m, 45, 29,
            EveryDay("06:00", "23:00"),
            Amenities.Covered | Amenities.Valet | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Garagem coberta na Ponta da Praia, com manobrista e vaga acessível perto da entrada.",
            null, LiveStatus.Unknown,
            ["coberto", "manobrista", "acessível"], 4.7),
        new(PlaceType.Parking,
            "Estacionamento Noite Aparecida", "Av. Pedro Lessa, 1.150 - Aparecida, Santos/SP", "Aparecida",
            -23.9784, -46.3113, 17m, 8m, null, null, 28, 9,
            EveryDay("16:00", "02:00"),
            Amenities.Cameras | Amenities.Valet | Amenities.Pix,
            "Estacionamento noturno na Aparecida, pensado para quem sai para jantar ou curtir a noite no bairro.",
            null, LiveStatus.Unknown,
            ["noturno", "manobrista"], 4.2),
        new(PlaceType.Parking,
            "Estacionamento Embaré Exemplo", "Av. Epitácio Pessoa, 210 - Embaré, Santos/SP", "Embaré",
            -23.9736, -46.3178, 14m, 7m, 52m, 310m, 20, 14,
            Hours: null,
            Amenities.Motorcycles | Amenities.Pix,
            "Pátio pequeno no Embaré, a poucos minutos da praia. Horário pelo WhatsApp.",
            null, LiveStatus.Unknown,
            ["aceita moto", "perto da praia"], 3.8),
        new(PlaceType.Parking,
            "Estacionamento José Menino Exemplo", "Av. Presidente Wilson, 1.420 - José Menino, Santos/SP", "José Menino",
            -23.9632, -46.3524, 12m, 6m, 48m, 270m, 38, 2,
            Commercial("07:00", "21:00", ("08:00", "18:00")),
            Amenities.Covered | Amenities.Pix,
            "Garagem coberta no José Menino, perto da divisa com São Vicente e da orla.",
            null, LiveStatus.Unknown,
            ["coberto", "mensalista"], 4.0),
        new(PlaceType.Parking,
            "Estacionamento Campo Grande Exemplo", "Av. Bernardino de Campos, 480 - Campo Grande, Santos/SP", "Campo Grande",
            -23.9571, -46.3402, 11m, 5m, 44m, null, 55, 41,
            Commercial("07:00", "22:00", ("07:00", "22:00"), ("08:00", "14:00")),
            Amenities.Covered | Amenities.Cameras | Amenities.Motorcycles | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Garagem ampla no Campo Grande, com vagas para moto e acesso facilitado.",
            null, LiveStatus.Unknown,
            ["coberto", "aceita moto", "acessível"], 4.4),

        // ----- Quiosques de praia (orla) -----
        new(PlaceType.BeachKiosk,
            "Quiosque Brisa Serena Exemplo", "Av. Presidente Wilson, s/n - Gonzaga, Santos/SP", "Gonzaga",
            -23.9689, -46.3282, 0m, 0m, null, null, 0, 0,
            Commercial("08:00", "19:00", ("08:00", "21:00"), ("08:00", "21:00")),
            Amenities.BeachService | Amenities.Showers | Amenities.Wifi | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Quiosque pé na areia no Gonzaga, com serviço de praia completo, chuveiro e porções para dividir sem pressa.",
            2, LiveStatus.Busy,
            ["porções", "caipirinha", "pé na areia", "guarda-sol"], 4.6),
        new(PlaceType.BeachKiosk,
            "Quiosque Maré Baixa Exemplo", "Av. Bartolomeu de Gusmão, s/n - Boqueirão, Santos/SP", "Boqueirão",
            -23.9763, -46.3208, 0m, 0m, null, null, 0, 0,
            EveryDay("07:30", "18:30"),
            Amenities.BeachService | Amenities.PetFriendly | Amenities.Pix,
            "Quiosque simples e barato no Boqueirão: água de coco gelada, milho verde e cadeira de praia sem burocracia.",
            1, LiveStatus.Quiet,
            ["água de coco", "milho verde", "cadeira de praia"], 4.1),
        new(PlaceType.BeachKiosk,
            "Quiosque Pôr do Sol Exemplo", "Av. Bartolomeu de Gusmão, s/n - Embaré, Santos/SP", "Embaré",
            -23.9748, -46.3159, 0m, 0m, null, null, 0, 0,
            Commercial("09:00", "22:00", ("09:00", "23:00"), ("09:00", "22:00")),
            Amenities.BeachService | Amenities.LiveMusic | Amenities.OutdoorArea | Amenities.Wifi | Amenities.Pix | Amenities.CreditCard,
            "Frutos do mar e música ao vivo no fim de tarde do Embaré, com mesas na areia para ver o pôr do sol.",
            3, LiveStatus.Moderate,
            ["frutos do mar", "música ao vivo", "pôr do sol"], 4.5),
        new(PlaceType.BeachKiosk,
            "Quiosque Areia Fina Exemplo", "Av. Bartolomeu de Gusmão, s/n - Aparecida, Santos/SP", "Aparecida",
            -23.9806, -46.3094, 0m, 0m, null, null, 0, 0,
            EveryDay("08:00", "19:00"),
            Amenities.BeachService | Amenities.KidsArea | Amenities.Showers | Amenities.Pix,
            "Quiosque familiar na Aparecida, com açaí, lanches rápidos e espaço para as crianças brincarem na areia.",
            2, LiveStatus.Unknown,
            ["açaí", "lanches", "espaço kids"], 4.0),
        new(PlaceType.BeachKiosk,
            "Quiosque Farol da Ponta Exemplo", "Av. Rei Alberto I, s/n - Ponta da Praia, Santos/SP", "Ponta da Praia",
            -23.9872, -46.2968, 0m, 0m, null, null, 0, 0,
            Commercial("10:00", "23:00", ("10:00", "23:00"), ("10:00", "22:00")),
            Amenities.BeachService | Amenities.Showers | Amenities.Wifi | Amenities.OutdoorArea | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Quiosque mais sofisticado da Ponta da Praia: frutos do mar, drinks autorais e vista para o canal.",
            4, LiveStatus.Busy,
            ["frutos do mar", "drinks autorais", "vista do canal"], 4.7),
        new(PlaceType.BeachKiosk,
            "Quiosque Vento Sul Exemplo", "Av. Presidente Wilson, s/n - José Menino, Santos/SP", "José Menino",
            -23.9644, -46.3506, 0m, 0m, null, null, 0, 0,
            EveryDay("08:00", "18:00"),
            Amenities.BeachService | Amenities.PetFriendly | Amenities.Pix | Amenities.CreditCard,
            "Pastel frito na hora e caldo de cana no José Menino, com serviço de praia e clima tranquilo.",
            1, LiveStatus.Moderate,
            ["pastel", "caldo de cana", "pé na areia"], 3.9),

        // ----- Bares (bairros variados) -----
        new(PlaceType.Bar,
            "Bar Esquina do Gonzaga Exemplo", "Rua Galeão Carvalhal, 120 - Gonzaga, Santos/SP", "Gonzaga",
            -23.9658, -46.3305, 0m, 0m, null, null, 0, 0,
            Commercial("17:00", "01:00", ("16:00", "02:00"), ("16:00", "23:00")),
            Amenities.LiveMusic | Amenities.OutdoorArea | Amenities.Wifi | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Bar de esquina no Gonzaga com chope gelado, petiscos para dividir e música ao vivo nos fins de semana.",
            3, LiveStatus.Busy,
            ["chope gelado", "música ao vivo", "petiscos"], 4.6),
        new(PlaceType.Bar,
            "Bar Beco do Centro Exemplo", "Rua do Comércio, 88 - Centro, Santos/SP", "Centro",
            -23.9348, -46.3271, 0m, 0m, null, null, 0, 0,
            Commercial("16:00", "23:00", ("15:00", "00:00")),
            Amenities.TvSports | Amenities.Pix | Amenities.CreditCard,
            "Bar raiz no Centro histórico: cerveja de garrafa, sinuca e samba de mesa no sábado à tarde.",
            1, LiveStatus.Quiet,
            ["samba", "cerveja de garrafa", "sinuca"], 4.2),
        new(PlaceType.Bar,
            "Bar Quintal da Vila Exemplo", "Rua Lucas Fortunato, 210 - Vila Mathias, Santos/SP", "Vila Mathias",
            -23.9539, -46.3347, 0m, 0m, null, null, 0, 0,
            Commercial("16:00", "23:00", ("12:00", "23:00"), ("12:00", "20:00")),
            Amenities.OutdoorArea | Amenities.PetFriendly | Amenities.KidsArea | Amenities.Wifi | Amenities.Pix | Amenities.CreditCard,
            "Quintal amplo na Vila Mathias, pet friendly e com espaço kids: porções, chope e clima de fim de tarde.",
            2, LiveStatus.Moderate,
            ["área externa", "pet friendly", "porções"], 4.4),
        new(PlaceType.Bar,
            "Bar TV do Campo Exemplo", "Av. Bernardino de Campos, 760 - Campo Grande, Santos/SP", "Campo Grande",
            -23.9586, -46.3428, 0m, 0m, null, null, 0, 0,
            EveryDay("15:00", "00:00"),
            Amenities.TvSports | Amenities.Wifi | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Bar esportivo no Campo Grande: futebol na TV, espetinhos na brasa e chope sempre gelado.",
            2, LiveStatus.Unknown,
            ["futebol na tv", "chope", "espetinhos"], 4.0),
        new(PlaceType.Bar,
            "Bar Noite da Encruzilhada Exemplo", "Av. Conselheiro Nébias, 540 - Encruzilhada, Santos/SP", "Encruzilhada",
            -23.9471, -46.3218, 0m, 0m, null, null, 0, 0,
            Commercial("18:00", "02:00", ("18:00", "03:00")),
            Amenities.LiveMusic | Amenities.Wifi | Amenities.Pix | Amenities.CreditCard,
            "Bar noturno na Encruzilhada com drinks clássicos, DJs convidados e pista pequena para dançar.",
            3, LiveStatus.Busy,
            ["drinks", "djs", "pista pequena"], 4.3),
        new(PlaceType.Bar,
            "Bar Varanda Aparecida Exemplo", "Av. Pedro Lessa, 980 - Aparecida, Santos/SP", "Aparecida",
            -23.9775, -46.3126, 0m, 0m, null, null, 0, 0,
            Commercial("17:00", "00:00", ("12:00", "01:00"), ("12:00", "22:00")),
            Amenities.OutdoorArea | Amenities.KidsArea | Amenities.Wifi | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Varanda agradável na Aparecida, com drinks autorais, tábua de frios e almoço de fim de semana.",
            4, LiveStatus.Moderate,
            ["drinks autorais", "varanda", "tábua de frios"], 4.8),

        // ----- Pizzarias -----
        new(PlaceType.Pizzeria,
            "Pizzaria Forno Alto Exemplo", "Rua Galeão Carvalhal, 310 - Gonzaga, Santos/SP", "Gonzaga",
            -23.9660, -46.3290, 0m, 0m, null, null, 0, 0,
            Commercial("18:00", "23:00", ("18:00", "00:00"), ("18:00", "23:00")),
            Amenities.Delivery | Amenities.AllYouCanEat | Amenities.WoodFiredOven | Amenities.Wifi | Amenities.OutdoorArea | Amenities.KidsArea | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Pizzaria de forno a lenha no Gonzaga, com rodízio de terça a quinta, salão para a família e delivery no bairro.",
            2, LiveStatus.Busy,
            ["forno a lenha", "rodízio", "delivery"], 4.6),
        new(PlaceType.Pizzeria,
            "Pizzaria Bairro & Massa Exemplo", "Av. Pedro Lessa, 640 - Aparecida, Santos/SP", "Aparecida",
            -23.9780, -46.3135, 0m, 0m, null, null, 0, 0,
            EveryDay("17:30", "23:30"),
            Amenities.Delivery | Amenities.Wifi | Amenities.PetFriendly | Amenities.Pix | Amenities.CreditCard,
            "Pizzaria de bairro na Aparecida, massa fina e delivery rápido para a região, com mesas pet friendly na calçada.",
            1, LiveStatus.Quiet,
            ["delivery rápido", "massa fina", "pet friendly"], 4.2),

        // ----- Cafés -----
        new(PlaceType.Cafe,
            "Café Maré Serena Exemplo", "Av. Epitácio Pessoa, 480 - Boqueirão, Santos/SP", "Boqueirão",
            -23.9740, -46.3235, 0m, 0m, null, null, 0, 0,
            Commercial("07:30", "19:00", ("08:00", "18:00"), ("08:00", "13:00")),
            Amenities.Wifi | Amenities.RemoteWork | Amenities.PetFriendly | Amenities.OutdoorArea | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Café especial no Boqueirão com mesas para trabalho remoto, wifi rápido, área externa e espaço pet friendly.",
            2, LiveStatus.Moderate,
            ["café especial", "trabalho remoto", "pet friendly"], 4.7),
        new(PlaceType.Cafe,
            "Café Esquina do Centro Exemplo", "Rua XV de Novembro, 180 - Centro, Santos/SP", "Centro",
            -23.9358, -46.3295, 0m, 0m, null, null, 0, 0,
            Commercial("07:00", "18:30", ("08:00", "14:00")),
            Amenities.Wifi | Amenities.RemoteWork | Amenities.Pix | Amenities.CreditCard,
            "Café de esquina no Centro histórico: coado na hora, pão de queijo e mesas com tomada para uma pausa de trabalho.",
            1, LiveStatus.Quiet,
            ["café coado", "pão de queijo", "trabalho remoto"], 4.3),

        // ----- Estúdios de beleza -----
        new(PlaceType.BeautyStudio,
            "Estúdio Beleza Serena Exemplo", "Av. Ana Costa, 620 - Gonzaga, Santos/SP", "Gonzaga",
            -23.9650, -46.3320, 0m, 0m, null, null, 0, 0,
            Commercial("09:00", "19:00", ("09:00", "17:00")),
            Amenities.OnlineBooking | Amenities.OnSiteParking | Amenities.Accessible | Amenities.Wifi | Amenities.Pix | Amenities.CreditCard,
            "Estúdio de beleza no Gonzaga com cabelo, unhas e sobrancelhas, agendamento online e estacionamento no local.",
            3, LiveStatus.Moderate,
            ["cabelo", "manicure", "agendamento online"], 4.8),
        new(PlaceType.BeautyStudio,
            "Estúdio Unha & Brilho Exemplo", "Av. Senador Feijó, 340 - Vila Mathias, Santos/SP", "Vila Mathias",
            -23.9535, -46.3340, 0m, 0m, null, null, 0, 0,
            Commercial("09:00", "18:30", ("09:00", "16:00")),
            Amenities.OnlineBooking | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Estúdio especializado em unhas e sobrancelhas na Vila Mathias, com agendamento online e atendimento pontual.",
            2, LiveStatus.Unknown,
            ["manicure", "pedicure", "sobrancelha"], 4.4),

        // ----- Sorveterias -----
        new(PlaceType.IceCreamShop,
            "Sorveteria Gelato da Orla Exemplo", "Av. Marechal Floriano Peixoto, 240 - Gonzaga, Santos/SP", "Gonzaga",
            -23.9668, -46.3308, 0m, 0m, null, null, 0, 0,
            Commercial("11:00", "22:00", ("11:00", "23:00"), ("11:00", "23:00")),
            Amenities.SelfService | Amenities.Acai | Amenities.Delivery | Amenities.OutdoorArea | Amenities.PetFriendly | Amenities.KidsArea | Amenities.Accessible | Amenities.Wifi | Amenities.Pix | Amenities.CreditCard,
            "Sorveteria self-service no Gonzaga, a poucos passos da praia: gelato artesanal, açaí batido na hora e área externa para a família.",
            2, LiveStatus.Busy,
            ["self-service", "açaí", "gelato artesanal"], 4.7),
        new(PlaceType.IceCreamShop,
            "Sorveteria Doce Maré Exemplo", "Av. Pedro Lessa, 820 - Aparecida, Santos/SP", "Aparecida",
            -23.9778, -46.3120, 0m, 0m, null, null, 0, 0,
            EveryDay("12:00", "22:00"),
            Amenities.Acai | Amenities.Delivery | Amenities.OutdoorArea | Amenities.KidsArea | Amenities.Pix | Amenities.CreditCard,
            "Sorveteria de bairro na Aparecida, com açaí montado do seu jeito, potes para levar e delivery rápido na região.",
            1, LiveStatus.Quiet,
            ["açaí", "sorvete artesanal", "delivery"], 4.4),

        // ----- Padarias -----
        new(PlaceType.Bakery,
            "Padaria Pão da Orla Exemplo", "Av. Bartolomeu de Gusmão, 180 - Aparecida, Santos/SP", "Aparecida",
            -23.9785, -46.3085, 0m, 0m, null, null, 0, 0,
            EveryDay("06:00", "21:00"),
            Amenities.Breakfast | Amenities.CustomOrders | Amenities.Delivery | Amenities.Wifi | Amenities.OutdoorArea | Amenities.PetFriendly | Amenities.KidsArea | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Padaria na Aparecida com pão francês saindo do forno ao longo do dia, café da manhã completo, encomendas de bolo e mesas na calçada.",
            2, LiveStatus.Busy,
            ["café da manhã", "pão artesanal", "encomendas"], 4.8),
        new(PlaceType.Bakery,
            "Padaria Trigo & Maré Exemplo", "Rua Oswaldo Cruz, 455 - Boqueirão, Santos/SP", "Boqueirão",
            -23.9675, -46.3285, 0m, 0m, null, null, 0, 0,
            Commercial("06:30", "20:00", ("07:00", "19:00")),
            Amenities.Breakfast | Amenities.CustomOrders | Amenities.Delivery | Amenities.Wifi | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Padaria de bairro no Boqueirão, com fermentação natural, salgados assados na hora e encomendas para festas.",
            1, LiveStatus.Moderate,
            ["fermentação natural", "salgados", "bolos"], 4.5),

        // ----- Perfumarias -----
        new(PlaceType.Perfumery,
            "Perfumaria Essência da Orla Exemplo", "Av. Ana Costa, 540 - Gonzaga, Santos/SP", "Gonzaga",
            -23.9662, -46.3318, 0m, 0m, null, null, 0, 0,
            Commercial("09:00", "19:00", ("09:00", "17:00")),
            Amenities.Samples | Amenities.GiftWrap | Amenities.CustomOrders | Amenities.Accessible | Amenities.Wifi | Amenities.Pix | Amenities.CreditCard,
            "Perfumaria no Gonzaga com tester e amostras na loja, kits com embalagem para presente e encomendas de fragrâncias importadas.",
            3, LiveStatus.Moderate,
            ["perfumes", "kits presente", "amostras"], 4.8),
        new(PlaceType.Perfumery,
            "Perfumaria Jardim & Maré Exemplo", "Av. Pedro Lessa, 720 - Aparecida, Santos/SP", "Aparecida",
            -23.9772, -46.3115, 0m, 0m, null, null, 0, 0,
            Commercial("09:30", "18:30", ("09:30", "16:00")),
            Amenities.Samples | Amenities.GiftWrap | Amenities.Accessible | Amenities.Pix | Amenities.CreditCard,
            "Perfumaria de bairro na Aparecida: fragrâncias para o dia a dia, cuidados com o corpo e presentes prontos para levar.",
            2, LiveStatus.Quiet,
            ["perfumes", "presentes", "cuidados"], 4.5),
    ];
}
