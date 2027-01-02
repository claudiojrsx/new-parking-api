using Parking.Application.Dtos;
using Parking.Domain.Entities;

namespace Parking.Application.Interfaces;

public interface IUserRepository
{
    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<User?> GetByGoogleSubjectAsync(string subject, CancellationToken cancellationToken = default);

    /// <summary>Conta por id (perfil /me), rastreada; null se não existir (ex.: token de conta já excluída).</summary>
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(User user, CancellationToken cancellationToken = default);

    /// <summary>Remove a conta (exclusão de conta; quem chama limpa os vínculos antes, na mesma transação).</summary>
    void Remove(User user);

    /// <summary>
    /// Roda <paramref name="work"/> numa transação do banco (commit no fim,
    /// rollback se lançar). A exclusão de conta usa para apagar locais,
    /// vínculos e a conta atomicamente — ou apaga tudo, ou nada.
    /// </summary>
    Task InTransactionAsync(Func<Task> work, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Usuários para a administração (busca por nome/e-mail), somente leitura.</summary>
    Task<IReadOnlyList<User>> ListForAdminAsync(string? search,
        CancellationToken cancellationToken = default);

    /// <summary>Total de contas (summary da administração).</summary>
    Task<int> CountAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Solicitações de acesso de dono num status (fila da administração),
    /// mais antigas primeiro. Só quem de fato solicitou entra — dono
    /// aprovado pelo grandfather/seed, sem solicitação, fica fora.
    /// Somente leitura.
    /// </summary>
    Task<IReadOnlyList<User>> ListOwnerRequestsAsync(OwnerAccessStatus status,
        CancellationToken cancellationToken = default);

    /// <summary>Quantas solicitações de dono aguardam análise (summary).</summary>
    Task<int> CountPendingOwnerRequestsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ids das solicitações de dono pending mais antigas (mesma definição
    /// da fila: pending e com solicitação de fato), até
    /// <paramref name="take"/> — a aprovação em massa carrega cada conta
    /// rastreada por id (<see cref="GetByIdAsync"/>) para uma falha não
    /// envenenar as demais. Somente leitura.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListPendingOwnerRequestIdsAsync(int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Quantas solicitações de dono estão num status, na mesma definição
    /// da fila (<see cref="ListOwnerRequestsAsync"/>: só quem de fato
    /// solicitou). A aprovação em massa reconta os pending ao fim para
    /// dizer quantos ficaram na fila.
    /// </summary>
    Task<int> CountOwnerRequestsAsync(OwnerAccessStatus status,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Limpa o rastreamento do contexto (descarta alterações ainda não
    /// gravadas). A aprovação em massa usa depois de uma falha individual
    /// para a gravação recusada não ser tentada de novo no item seguinte;
    /// o próximo item é recarregado do banco.
    /// </summary>
    void ClearChangeTracker();
}

/// <summary>
/// Favoritos sincronizados da conta (tabela UserFavorites). Favoritar sem
/// login continua só no aparelho; aqui é a lista de quem tem conta.
/// </summary>
public interface IFavoriteRepository
{
    /// <summary>Favoritos da conta com o local carregado, mais recentes primeiro.</summary>
    Task<IReadOnlyList<UserFavorite>> ListByUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Favorito específico da conta, rastreado; null se não favoritou este local.</summary>
    Task<UserFavorite?> GetAsync(Guid userId, Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca favorito novo como inserção via DbSet (Id já nasce preenchido;
    /// pela navegação de entidade rastreada viraria UPDATE — a lição dos
    /// horários da semana).
    /// </summary>
    void Add(UserFavorite favorite);

    void Remove(UserFavorite favorite);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IParkingLotEventRepository
{
    /// <summary>Dos ids dados, quais são estacionamentos ativos (registro público ignora o resto).</summary>
    Task<IReadOnlyList<Guid>> ListActiveIdsAsync(IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default);

    Task AddRangeAsync(IEnumerable<ParkingLotEvent> events,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Eventos dos lotes dados num intervalo [fromUtc, toUtc), somente
    /// leitura. A agregação por dia (fuso America/Sao_Paulo) é do serviço.
    /// </summary>
    Task<IReadOnlyList<ParkingLotEvent>> ListByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, DateTime fromUtc, DateTime toUtc,
        CancellationToken cancellationToken = default);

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

/// <summary>
/// Projeção leve de um local público para o mapa de calor de
/// movimento: só o que o cálculo de intensidade usa (tipo, coordenada
/// pública, movimento informado e ocupação de vagas), sem carregar
/// fotos/horários/cardápio nem dado do dono. Quem filtra frescor
/// (janela de horas), recorte do mapa e intensidade é o serviço.
/// </summary>
public record LiveMovementProjection(
    Guid Id,
    PlaceType Type,
    double Latitude,
    double Longitude,
    LiveStatus LiveStatus,
    DateTime? LiveStatusUpdatedAt,
    int? TotalSpots,
    int? AvailableSpots,
    DateTime? AvailabilityUpdatedAt);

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

    /// <summary>
    /// Projeção leve dos locais ativos e aprovados que têm algum sinal
    /// de movimento (movimento informado diferente de Unknown ou
    /// vagas com total conhecido maior que zero), para o mapa de calor
    /// público. Somente leitura, sem filhos: uma consulta projetada
    /// só com as colunas do cálculo. Frescor/recorte/intensidade são
    /// do serviço — aqui volta todo sinal existente, mesmo velho.
    /// </summary>
    Task<IReadOnlyList<LiveMovementProjection>> ListPublicLiveMovementAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Estacionamentos ativos dos ids dados (favoritos do aparelho, somente
    /// leitura). Ids inexistentes ou inativos simplesmente não voltam —
    /// quem chama limpa os favoritos mortos.
    /// </summary>
    Task<IReadOnlyList<ParkingLot>> ListActiveByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    Task AddAsync(ParkingLot parkingLot, CancellationToken cancellationToken = default);

    /// <summary>
    /// Todos os locais do dono, incluindo desativados (exclusão lógica),
    /// somente leitura e sem filhos: perfil (placesCount), exportação e
    /// exclusão de conta precisam enxergar também os inativos.
    /// </summary>
    Task<IReadOnlyList<ParkingLot>> ListAllByOwnerAsync(Guid ownerId,
        CancellationToken cancellationToken = default);

    /// <summary>Quantos locais o dono tem, incluindo desativados.</summary>
    Task<int> CountByOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Dos ids dados, quais são locais que existem (ativos ou não) — o
    /// merge de favoritos ignora id inexistente e aceita inativo.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListExistingIdsAsync(IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Apaga o local de vez, com todos os filhos (preços, vagas, horários,
    /// fotos, cardápio, câmeras, agenda de eventos, campanhas e cupons pegos nelas, avaliações
    /// do local, métricas, reservas feitas nele e favoritos de qualquer
    /// conta apontando para
    /// ele), em ordem segura para as FKs Restrict dos dois providers.
    /// Devolve os caminhos das fotos (galeria + cardápio) para quem chama
    /// apagar os arquivos depois do commit. Usado só na exclusão de conta
    /// confirmada — o DELETE comum do dono continua sendo exclusão lógica.
    /// Exige transação aberta de quem chama para ser tudo-ou-nada.
    /// </summary>
    Task<IReadOnlyList<string>> HardDeleteWithChildrenAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca horários novos como inserção. Necessário porque o OpeningHour
    /// já nasce com Id preenchido: adicionado só pela navegação de um
    /// ParkingLot já rastreado, o EF Core o trataria como existente
    /// (Modified) e geraria UPDATE em vez de INSERT.
    /// </summary>
    void AddOpeningHours(IEnumerable<OpeningHour> openingHours);

    /// <summary>
    /// Marca fotos novas da galeria como inserção (mesmo motivo dos
    /// horários: Id já preenchido + navegação de lote rastreado viraria
    /// UPDATE em vez de INSERT).
    /// </summary>
    void AddPhotos(IEnumerable<ParkingLotPhoto> photos);

    /// <summary>Remove uma foto da galeria (o arquivo é apagado pelo serviço).</summary>
    void RemovePhoto(ParkingLotPhoto photo);

    /// <summary>
    /// Locais para a administração (filtro por status de aprovação e/ou
    /// busca por nome/endereço/bairro), com dono e filhos da prévia,
    /// rastreados para a decisão gravar no mesmo contexto. Inclui
    /// desativados? Não: exclusão lógica do dono sai da fila.
    /// </summary>
    Task<IReadOnlyList<ParkingLot>> ListForAdminAsync(
        PlaceApprovalStatus? status, string? search,
        CancellationToken cancellationToken = default);

    /// <summary>Local com dono e filhos da prévia, rastreado (decisão da administração).</summary>
    Task<ParkingLot?> GetForAdminAsync(Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>Contagem de locais ativos por status de aprovação (summary).</summary>
    Task<IReadOnlyDictionary<PlaceApprovalStatus, int>> CountByApprovalStatusAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ids dos locais pending ativos mais antigos (fila de aprovação:
    /// local desativado pelo dono fica fora, como em
    /// <see cref="ListForAdminAsync"/>), até <paramref name="take"/> — a
    /// aprovação em massa carrega cada local rastreado por id
    /// (<see cref="GetForAdminApprovalAsync"/>) para uma falha não
    /// envenenar os demais. Somente leitura.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListPendingPlaceIdsForAdminAsync(int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Local ativo com o dono carregado, rastreado, sem os filhos da
    /// prévia — é o que a aprovação (individual em massa) precisa para
    /// gravar a decisão e avisar o dono, sem carregar fotos/horários de
    /// cada item da fila. Null se não existir ou estiver desativado.
    /// </summary>
    Task<ParkingLot?> GetForAdminApprovalAsync(Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Limpa o rastreamento do contexto (descarta alterações ainda não
    /// gravadas). A aprovação em massa usa depois de uma falha individual
    /// para a gravação recusada não ser tentada de novo no item seguinte;
    /// o próximo item é recarregado do banco.
    /// </summary>
    void ClearChangeTracker();

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IMenuRepository
{
    /// <summary>
    /// Categorias do cardápio do local com os itens, rastreadas e
    /// ordenadas por SortOrder (itens idem). Vazio = sem cardápio.
    /// </summary>
    Task<IReadOnlyList<MenuCategory>> ListCategoriesAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Quantidade de itens do cardápio de vários locais numa consulta só
    /// (hasMenu/menuItemCount dos cards, sem N+1). Local sem item não
    /// volta no dicionário.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, int>> ItemCountsByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca categoria nova como inserção via DbSet. Necessário porque a
    /// categoria já nasce com Id preenchido: adicionada só pela navegação
    /// de um ParkingLot rastreado, o EF Core a trataria como existente
    /// (Modified) e geraria UPDATE em vez de INSERT — a lição dos
    /// horários da semana.
    /// </summary>
    void AddCategory(MenuCategory category);

    /// <summary>Marca item novo como inserção via DbSet (mesmo motivo da categoria).</summary>
    void AddItem(MenuItem item);

    /// <summary>Remove a categoria (itens caem em cascata; arquivos são do serviço).</summary>
    void RemoveCategory(MenuCategory category);

    /// <summary>Remove um item (o arquivo da foto é apagado pelo serviço).</summary>
    void RemoveItem(MenuItem item);

    /// <summary>Marca grupo de adicionais novo como inserção via DbSet.</summary>
    void AddOptionGroup(MenuItemOptionGroup group);

    /// <summary>Remove um grupo de adicionais (opções caem em cascata).</summary>
    void RemoveOptionGroup(MenuItemOptionGroup group);

    /// <summary>Marca opção nova como inserção via DbSet.</summary>
    void AddOption(MenuItemOption option);

    /// <summary>Remove uma opção de um grupo.</summary>
    void RemoveOption(MenuItemOption option);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IReviewRepository
{
    /// <summary>Avaliação do aparelho (pelo hash do token) num lote, rastreada; null se ainda não avaliou.</summary>
    Task<Review?> GetByLotAndTokenHashAsync(Guid parkingLotId, string reviewerTokenHash,
        CancellationToken cancellationToken = default);

    /// <summary>Avaliação por id, rastreada (moderação do dono confere o lote).</summary>
    Task<Review?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Página de avaliações de um lote, mais recentes primeiro. Com
    /// <paramref name="onlyVisible"/>, as ocultas pela moderação ficam fora.
    /// </summary>
    Task<IReadOnlyList<Review>> ListByLotAsync(Guid parkingLotId, bool onlyVisible,
        int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>Contagens do lote: visíveis, ocultas e distribuição por nota (só visíveis).</summary>
    Task<(int Visible, int Hidden, IReadOnlyDictionary<int, int> DistributionByRating)>
        CountByLotAsync(Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Média/contagem das avaliações visíveis de vários lotes numa consulta
    /// só (cards da busca e do dono, sem N+1). Lote sem avaliação não volta
    /// no dicionário.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ReviewAggregate>> AggregatesByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, CancellationToken cancellationToken = default);

    Task AddAsync(Review review, CancellationToken cancellationToken = default);
    void Remove(Review review);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Avaliação da conta num local, rastreada; null se a conta ainda não avaliou o local.</summary>
    Task<Review?> GetByLotAndUserAsync(Guid parkingLotId, Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Avaliação por id com o local carregado, rastreada (minhas avaliações / editar / apagar).</summary>
    Task<Review?> GetByIdWithLotAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Avaliações da conta com o local carregado, mais recentes primeiro (GET /me/reviews e exportação).</summary>
    Task<IReadOnlyList<Review>> ListByUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Quantas avaliações a conta fez (resumo da exclusão pelo admin).</summary>
    Task<int> CountByUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Avaliações deste aparelho (hash do token) em qualquer local,
    /// rastreadas (merge no login: vincula as sem dono à conta).
    /// </summary>
    Task<IReadOnlyList<Review>> ListByTokenHashAsync(string reviewerTokenHash,
        CancellationToken cancellationToken = default);
}

public interface IPlaceCameraRepository
{
    /// <summary>
    /// Câmeras do local (públicas e privadas), rastreadas e ordenadas por
    /// SortOrder. Vazio = sem câmera cadastrada.
    /// </summary>
    Task<IReadOnlyList<PlaceCamera>> ListByLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Câmeras de vários locais numa consulta só (hasLiveCamera/
    /// liveCameraCount e a lista de câmeras dos cards/detalhe, sem N+1),
    /// agrupadas por local e ordenadas por SortOrder. Com
    /// <paramref name="onlyPublic"/>, as privadas nem são carregadas — é o
    /// caminho público, para a URL de câmera privada nunca vazar. Local
    /// sem câmera (ou sem pública) não volta no dicionário.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<PlaceCamera>>> ListByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, bool onlyPublic,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca câmera nova como inserção via DbSet. Necessário porque a
    /// câmera já nasce com Id preenchido: adicionada só pela navegação de
    /// um ParkingLot rastreado, o EF Core a trataria como existente
    /// (Modified) e geraria UPDATE em vez de INSERT — a lição dos
    /// horários da semana.
    /// </summary>
    void Add(PlaceCamera camera);

    /// <summary>Remove uma câmera do local.</summary>
    void Remove(PlaceCamera camera);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface ICouponRepository
{
    /// <summary>Campanhas do local (todas, rastreadas), mais recentes primeiro.</summary>
    Task<IReadOnlyList<CouponCampaign>> ListCampaignsByLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>Campanha por id, rastreada; null se não existir (quem chama confere o local).</summary>
    Task<CouponCampaign?> GetCampaignByIdAsync(Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Campanhas públicas do local: ativas e dentro da janela em
    /// <paramref name="nowUtc"/> (inclui esgotada, para a tela mostrar o
    /// estado), somente leitura, vencendo primeiro.
    /// </summary>
    Task<IReadOnlyList<CouponCampaign>> ListPublicCampaignsAsync(Guid parkingLotId,
        DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Contadores (pegos/resgatados) de várias campanhas numa consulta só.
    /// Campanha sem nenhum cupom pego não volta no dicionário.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, CouponCampaignCounts>> CountsByCampaignsAsync(
        IReadOnlyCollection<Guid> campaignIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Quantas campanhas pegáveis agora (ativas, na janela e não esgotadas)
    /// cada local tem, numa consulta agrupada só (hasCoupon/couponCount dos
    /// cards, sem N+1). Local sem campanha pegável não volta no dicionário.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, int>> AvailableCountsByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Cupom já pego por este aparelho (hash do token) na campanha, rastreado.</summary>
    Task<CouponClaim?> GetClaimByCampaignAndTokenHashAsync(Guid campaignId,
        string deviceTokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cupom pelo código normalizado, com campanha e local. Sem
    /// <paramref name="tracked"/> é somente leitura (primeira leitura da
    /// validação, antes do lock); com, vem rastreado para marcar o resgate
    /// — e precisa ser a primeira leitura rastreada dele no contexto, para
    /// não devolver valor velho do tracker depois do lock.
    /// </summary>
    Task<CouponClaim?> GetClaimByCodeAsync(string code, bool tracked = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cupons de vários códigos normalizados, com campanha e local, somente
    /// leitura (status em lote). Código desconhecido simplesmente não volta.
    /// </summary>
    Task<IReadOnlyList<CouponClaim>> ListClaimsByCodesAsync(
        IReadOnlyCollection<string> codes, CancellationToken cancellationToken = default);

    /// <summary>Cupom já pego por esta conta na campanha, rastreado; null se a conta ainda não pegou.</summary>
    Task<CouponClaim?> GetClaimByCampaignAndUserAsync(Guid campaignId, Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cupons vinculados à conta, com campanha e local, somente leitura,
    /// pegos mais recentemente primeiro (GET /me/coupons e exportação).
    /// </summary>
    Task<IReadOnlyList<CouponClaim>> ListClaimsByUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cupons deste aparelho (hash do token) em qualquer campanha,
    /// rastreados e com a campanha carregada (merge no login: vincula os
    /// sem dono à conta, sem roubar de outra conta).
    /// </summary>
    Task<IReadOnlyList<CouponClaim>> ListClaimsByDeviceTokenHashAsync(
        string deviceTokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cupons vinculados à conta, rastreados (exclusão de conta desvincula
    /// um a um: o código continua validável, sem dono).
    /// </summary>
    Task<IReadOnlyList<CouponClaim>> ListTrackedClaimsByUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Quantos cupons a conta pegou (resumo da exclusão pelo admin).</summary>
    Task<int> CountClaimsByUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Remove um cupom pego (duplicado anônimo invalidado no merge).</summary>
    void RemoveClaim(CouponClaim claim);

    /// <summary>Quantos cupons já foram pegos na campanha (limite é de pegos).</summary>
    Task<int> CountClaimsAsync(Guid campaignId, CancellationToken cancellationToken = default);

    /// <summary>Quantos cupons da campanha já foram resgatados.</summary>
    Task<int> CountRedeemedAsync(Guid campaignId, CancellationToken cancellationToken = default);

    /// <summary>Marca campanha nova como inserção via DbSet (mesmo motivo das câmeras).</summary>
    void AddCampaign(CouponCampaign campaign);

    /// <summary>Remove a campanha (cupons pegos caem em cascata).</summary>
    void RemoveCampaign(CouponCampaign campaign);

    /// <summary>Marca cupom pego novo como inserção via DbSet.</summary>
    void AddClaim(CouponClaim claim);

    /// <summary>
    /// Trava a linha da campanha até o fim da transação (SELECT ... FOR
    /// UPDATE no Postgres, UPDLOCK no SQL Server): serializa pegar cupom e
    /// validar da mesma campanha, para o limite e o uso único valerem sob
    /// concorrência. False = campanha não existe. Exige transação aberta
    /// (<see cref="InTransactionAsync{T}"/>).
    /// </summary>
    Task<bool> LockCampaignAsync(Guid campaignId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Roda <paramref name="work"/> numa transação do banco (commit no fim,
    /// rollback se lançar). Claim e validação usam para o lock da campanha
    /// + escrita + evento de métrica serem atômicos.
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<Task<T>> work,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// SaveChanges que devolve false em vez de lançar quando um índice
    /// único barra a gravação (colisão de código gerado ou corrida de
    /// aparelho) — quem chama desfaz a transação e tenta de novo. Outros
    /// erros continuam lançando.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Totais gerais de cupons pegos/resgatados (summary da administração).</summary>
    Task<(int Claimed, int Redeemed)> TotalsAsync(
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Central de alertas: avisos por conta (UserNotifications) e as
/// consultas de geração (quem favoritou o local, com a preferência da
/// categoria ligada, sem o dono, sem conta bloqueada e já descontando
/// dedupe/anti-spam). A regra de quando gerar e os textos ficam no
/// NotificationService; aqui é só acesso a dados.
/// </summary>
public interface INotificationRepository
{
    /// <summary>Avisos da conta, recentes primeiro, até <paramref name="take"/>.</summary>
    Task<IReadOnlyList<UserNotification>> ListByUserAsync(Guid userId, int take,
        CancellationToken cancellationToken = default);

    Task<int> CountUnreadAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Aviso da própria conta (tracked); de outra conta é null (404 na API).</summary>
    Task<UserNotification?> GetByIdForUserAsync(Guid id, Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Marca todos os não lidos da conta como lidos em <paramref name="nowUtc"/>.</summary>
    Task MarkAllReadAsync(Guid userId, DateTime nowUtc,
        CancellationToken cancellationToken = default);

    void AddRange(IEnumerable<UserNotification> notifications);

    /// <summary>
    /// Contas que favoritaram o local e podem receber aviso de cupom:
    /// preferência de cupons ligada, não bloqueadas, diferentes do dono e
    /// ainda sem aviso com esta <paramref name="dedupeKey"/> (um por
    /// conta por campanha — reativar não duplica).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListCouponRecipientIdsAsync(Guid placeId,
        Guid excludeUserId, string dedupeKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Contas que favoritaram o local e podem receber aviso de evento
    /// novo da agenda: preferência de eventos ligada, não bloqueadas,
    /// diferentes do dono e ainda sem aviso com esta
    /// <paramref name="dedupeKey"/> (um por conta por evento — reativar
    /// não duplica).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListEventRecipientIdsAsync(Guid placeId,
        Guid excludeUserId, string dedupeKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Contas que favoritaram o local e podem receber aviso de
    /// movimento deste <paramref name="type"/>: preferência de movimento
    /// ligada, não bloqueadas, diferentes do dono e sem aviso do mesmo
    /// tipo para o mesmo local desde <paramref name="sinceUtc"/>
    /// (anti-spam de 6h por conta+local+tipo).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListMovementRecipientIdsAsync(Guid placeId,
        Guid excludeUserId, string type, DateTime sinceUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Contas administradoras que podem receber aviso da categoria
    /// admin: e-mail na lista <paramref name="adminEmails"/> (já
    /// normalizados em minúsculas por quem chama — o e-mail gravado é
    /// sempre minúsculo), preferência de administração ligada, não
    /// bloqueadas, diferentes do autor da ação
    /// (<paramref name="excludeUserId"/>: admin não se autonotifica) e
    /// ainda sem aviso com esta <paramref name="dedupeKey"/> (o mesmo
    /// evento não duplica; reenvio novo tem chave nova).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListAdminRecipientIdsAsync(
        IReadOnlyCollection<string> adminEmails, Guid excludeUserId,
        string dedupeKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cupons pegos pela conta, não resgatados, cuja campanha vence em
    /// (now, <paramref name="untilUtc"/>] — candidatos da geração
    /// preguiçosa do couponExpiring (o dedupe por claim é conferido com
    /// <see cref="ListExistingDedupeKeysAsync"/>). Traz campanha e local
    /// para montar o texto.
    /// </summary>
    Task<IReadOnlyList<CouponClaim>> ListExpiringClaimsAsync(
        Guid userId, DateTime nowUtc, DateTime untilUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Quais destas chaves de dedupe a conta já tem aviso.</summary>
    Task<IReadOnlyList<string>> ListExistingDedupeKeysAsync(Guid userId,
        IReadOnlyCollection<string> dedupeKeys,
        CancellationToken cancellationToken = default);

    /// <summary>Retenção: apaga avisos lidos há mais tempo que o corte.</summary>
    Task DeleteReadOlderThanAsync(Guid userId, DateTime readBeforeUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Retenção: mantém só os <paramref name="keep"/> avisos mais recentes da conta.</summary>
    Task TrimToLatestAsync(Guid userId, int keep,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// SaveChanges que devolve false (limpando o tracker) quando o índice
    /// único de dedupe barra a gravação — corrida de geração preguiçosa
    /// ou de reativação simultânea: o aviso já existe, então quem chama
    /// segue sem duplicar e sem quebrar a operação principal. Outros
    /// erros continuam lançando.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Agenda de eventos dos locais (tabela PlaceEvents): CRUD do dono e a
/// leitura dos eventos ativos para a agenda pública (ocorrências,
/// hasEvents/todayEvent e o filtro "acontecendo hoje" são calculados na
/// Application a partir desta lista — no máximo 30 por local).
/// </summary>
public interface IPlaceEventRepository
{
    /// <summary>Eventos do local (ativos e pausados), rastreados.</summary>
    Task<IReadOnlyList<PlaceEvent>> ListByLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Eventos de vários locais numa consulta só (eventCount do dono e
    /// hasEvents/eventCount/todayEvent dos cards, sem N+1), agrupados
    /// por local. Com <paramref name="onlyActive"/>, os pausados nem são
    /// carregados — é o caminho público. Local sem evento (ou sem ativo)
    /// não volta no dicionário.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<PlaceEvent>>> ListByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, bool onlyActive,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca evento novo como inserção via DbSet. Necessário porque o
    /// evento já nasce com Id preenchido: adicionado só pela navegação de
    /// um ParkingLot rastreado, o EF Core o trataria como existente
    /// (Modified) e geraria UPDATE em vez de INSERT — a lição dos
    /// horários da semana.
    /// </summary>
    void Add(PlaceEvent placeEvent);

    /// <summary>Remove um evento da agenda do local.</summary>
    void Remove(PlaceEvent placeEvent);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Pontos de fidelidade: livro-razão (PointTransactions) + saldo
/// materializado na conta (User.PointsBalance). Crédito e débito rodam
/// dentro da transação de quem chama (validação do cupom / claim da
/// recompensa), com lock da linha do usuário para serializar operações
/// simultâneas da mesma conta nos dois providers — saldo nunca fica
/// negativo nem em corrida (check constraint no banco é a última rede).
/// </summary>
public interface IPointsRepository
{
    /// <summary>
    /// Lançamentos da conta, recentes primeiro. Sem
    /// <paramref name="take"/>, o histórico completo (exportação).
    /// Somente leitura; isolamento total (só a própria conta).
    /// </summary>
    Task<IReadOnlyList<PointTransaction>> ListByUserAsync(Guid userId,
        int? take = null, CancellationToken cancellationToken = default);

    /// <summary>Marca lançamento novo como inserção via DbSet (lição dos horários).</summary>
    void Add(PointTransaction transaction);

    /// <summary>
    /// Trava a linha do usuário até o fim da transação (SELECT ... FOR
    /// UPDATE no Postgres, UPDLOCK no SQL Server), no mesmo padrão do
    /// lock de campanha. False = conta não existe. Exige transação
    /// aberta de quem chama. Depois do lock, quem chama relê o usuário
    /// (<see cref="ReloadUserAsync"/>) para enxergar o saldo já
    /// atualizado por quem estava na frente na fila.
    /// </summary>
    Task<bool> LockUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Recarrega a conta do banco no mesmo contexto (descarta valores
    /// velhos do tracker lidos antes do lock). Null se a conta sumiu.
    /// </summary>
    Task<User?> ReloadUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Campanhas-recompensa pegáveis agora em qualquer local: custo de
    /// pontos preenchido, ativas, dentro da janela e de local ativo e
    /// aprovado, com o local carregado, ordenadas por custo crescente
    /// (desempate: vencendo primeiro). Esgotadas ainda vêm — quem chama
    /// desconta os pegos e tira as sem vaga. Somente leitura.
    /// </summary>
    Task<IReadOnlyList<CouponCampaign>> ListRewardCampaignsAsync(
        DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Soma dos saldos de todas as contas (pontos em circulação, summary
    /// da administração).
    /// </summary>
    Task<long> TotalInCirculationAsync(
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Reservas de mesa/vaga (tabela Reservations): pedido do visitante,
/// gestão do dono e a contagem de capacidade. A regra de quando aceitar
/// (horário de funcionamento, capacidade por tipo, transições) fica no
/// ReservationService; aqui é só acesso a dados + o lock da linha do
/// local que serializa os pedidos simultâneos.
/// </summary>
public interface IReservationRepository
{
    /// <summary>
    /// Reserva por id, rastreada, com local e visitante carregados (DTO,
    /// aviso e expiração preguiçosa); null se não existir. Quem chama
    /// confere dono/visitante (alheia é 404 na API).
    /// </summary>
    Task<Reservation?> GetByIdAsync(Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reservas da conta visitante, rastreadas e com o local carregado
    /// (GET /me/reservations e exportação; rastreadas para a expiração
    /// preguiçosa persistir). A ordenação (próximas primeiro, depois
    /// histórico) é do serviço.
    /// </summary>
    Task<IReadOnlyList<Reservation>> ListByUserAsync(Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reservas de um local, rastreadas e com visitante e local
    /// carregados (lista do dono; rastreadas para a expiração
    /// preguiçosa persistir). Filtros de status/data e ordenação são do
    /// serviço.
    /// </summary>
    Task<IReadOnlyList<Reservation>> ListByLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reservas de todos os locais ATIVOS do dono, rastreadas e com
    /// visitante e local carregados (central do dono,
    /// GET /me/owner-reservations; rastreadas para a expiração
    /// preguiçosa persistir). Local desativado fica de fora, igual às
    /// ações do dono (404). Filtros (local/status/período/busca),
    /// contadores, ordenação e teto são do serviço.
    /// </summary>
    Task<IReadOnlyList<Reservation>> ListByOwnerAsync(Guid ownerId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reservas que consomem capacidade no intervalo [startsAtUtc,
    /// endsAtUtc): pendentes não expiradas (início ainda no futuro em
    /// <paramref name="nowUtc"/>) e confirmadas sobrepostas ao
    /// intervalo, somente leitura. Quem chama soma o consumo conforme
    /// o tipo do local (vagas = partySize; mesa = 1 por reserva).
    /// Exige o lock do local já tomado (<see cref="LockLotAsync"/>),
    /// para a contagem não mudar entre conferir e gravar.
    /// </summary>
    Task<IReadOnlyList<Reservation>> ListOverlappingAsync(Guid parkingLotId,
        DateTime startsAtUtc, DateTime endsAtUtc, DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Pedidos pendentes não expirados (início no futuro) de vários
    /// locais numa consulta agrupada só (pendingReservationsCount dos
    /// cards do dono, sem N+1). Local sem pendente não volta no
    /// dicionário.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, int>> PendingCountsByLotsAsync(
        IReadOnlyCollection<Guid> parkingLotIds, DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Total de pedidos pendentes não expirados em toda a plataforma
    /// (pendingReservations do summary da administração).
    /// </summary>
    Task<int> CountPendingAsync(DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca reserva nova como inserção via DbSet. Necessário porque a
    /// reserva já nasce com Id preenchido: adicionada só pela navegação
    /// de entidade rastreada, o EF Core a trataria como existente
    /// (Modified) e geraria UPDATE em vez de INSERT — a lição dos
    /// horários da semana.
    /// </summary>
    void Add(Reservation reservation);

    /// <summary>
    /// Marca um item de serviço do agendamento como inserção via
    /// DbSet (filho novo com Id preenchido, mesma lição da reserva).
    /// </summary>
    void AddServiceItem(ReservationServiceItem item);

    /// <summary>
    /// Trava a linha do local até o fim da transação (SELECT ... FOR
    /// UPDATE no Postgres, UPDLOCK, ROWLOCK no SQL Server), no mesmo
    /// padrão do lock de campanha: serializa pedidos simultâneos do
    /// mesmo local (a capacidade vale sob concorrência — N pedidos pela
    /// última vaga/mesa, só os que cabem entram) e as decisões sobre
    /// as reservas dele. False = local não existe. Exige transação
    /// aberta (<see cref="InTransactionAsync{T}"/>). Depois do lock,
    /// quem chama relê o local/reserva para enxergar o estado já
    /// atualizado por quem estava na frente na fila.
    /// </summary>
    Task<bool> LockLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Recarrega a reserva do banco no mesmo contexto (descarta valores
    /// velhos do tracker lidos antes do lock). As navegações já
    /// carregadas (local/visitante) ficam.
    /// </summary>
    Task ReloadAsync(Reservation reservation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Roda <paramref name="work"/> numa transação do banco (commit no
    /// fim, rollback se lançar). Pedido e decisões usam para lock +
    /// conferência + escrita (+ evento de métrica) serem atômicos.
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<Task<T>> work,
        CancellationToken cancellationToken = default);

/// <summary>
    /// Agendamentos de estúdio CONFIRMADOS da conta começando na janela
    /// (fromUtc, toUtc], com o local carregado, somente leitura — é a
    /// fonte do lembrete preguiçoso da central de alertas
    /// (reservationReminder, ver NotificationService).
    /// </summary>
    Task<IReadOnlyList<Reservation>> ListConfirmedStudioStartingBetweenAsync(
        Guid userId, DateTime fromUtc, DateTime toUtc,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Agenda de verdade do estúdio de beleza: profissionais (com serviços
/// que atendem e jornada), bloqueios e a limpeza dos vínculos quando
/// serviço/categoria/profissional é excluído. A regra de quando
/// aceitar (grade, plano, posse) fica no StudioBookingService/
/// ReservationService; aqui é só acesso a dados. Filhos novos entram
/// via DbSet (Id já preenchido + navegação de pai rastreado viraria
/// UPDATE em vez de INSERT — a lição dos horários da semana).
/// </summary>
public interface IStudioRepository
{
    /// <summary>
    /// Profissionais do local com serviços e jornada, rastreados e por
    /// sortOrder (área do dono e leitura pública filtram depois).
    /// </summary>
    Task<IReadOnlyList<StudioProfessional>> ListProfessionalsAsync(
        Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>Profissional por id com serviços/jornada, rastreado; null se não existir.</summary>
    Task<StudioProfessional?> GetProfessionalAsync(Guid professionalId,
        CancellationToken cancellationToken = default);

    void AddProfessional(StudioProfessional professional);

    /// <summary>Remove o profissional (serviços/jornada caem em cascata).</summary>
    void RemoveProfessional(StudioProfessional professional);

    void AddProfessionalService(StudioProfessionalService link);

    void RemoveProfessionalService(StudioProfessionalService link);

    void AddWorkingHour(StudioProfessionalWorkingHour hour);

    void RemoveWorkingHour(StudioProfessionalWorkingHour hour);

    /// <summary>Bloqueios do local com o profissional carregado, rastreados.</summary>
    Task<IReadOnlyList<StudioTimeBlock>> ListBlocksAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>Bloqueio por id, rastreado; null se não existir.</summary>
    Task<StudioTimeBlock?> GetBlockAsync(Guid blockId,
        CancellationToken cancellationToken = default);

    void AddBlock(StudioTimeBlock block);

    void RemoveBlock(StudioTimeBlock block);

    /// <summary>
    /// Apaga os vínculos profissional↔serviço dos serviços dados
    /// (excluir item/categoria do cardápio: a FK do join é Restrict,
    /// então a limpeza é explícita). ExecuteDelete, sem rastrear.
    /// </summary>
    Task RemoveServiceLinksAsync(IReadOnlyCollection<Guid> menuItemIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Desvincula agendamentos dos serviços dados (ServiceId vira null;
    /// o snapshot fica). No PostgreSQL o SET NULL da FK faria isso; no
    /// SQL Server a FK é Restrict (multiple cascade paths) e quem
    /// desvincula é esta chamada, antes de excluir o serviço.
    /// </summary>
    Task DetachReservationsFromServicesAsync(
        IReadOnlyCollection<Guid> menuItemIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Desvincula agendamentos do profissional (ProfessionalId vira
    /// null; o snapshot fica) — mesmo motivo do método acima.
    /// </summary>
    Task DetachReservationsFromProfessionalAsync(Guid professionalId,
        CancellationToken cancellationToken = default);

    /// <summary>Apaga os bloqueios só daquele profissional (exclusão dele).</summary>
    Task RemoveBlocksOfProfessionalAsync(Guid professionalId,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Comanda digital (configuração, mesas, sessões de validação e
/// pedidos): aqui é só acesso a dados + o lock da linha do local que
/// serializa pedidos/decisões simultâneos, no mesmo padrão das
/// reservas. A regra (tipo com comida, plano Pro, validação vigente,
/// tetos anti-spam, transições) fica no MenuOrderService. Filhos novos
/// entram via DbSet (Id já preenchido + navegação de pai rastreado
/// viraria UPDATE em vez de INSERT — a lição dos horários da semana).
/// </summary>
public interface IMenuOrderRepository
{
    /// <summary>Configuração da comanda do local, rastreada; null = nunca configurou (desligado).</summary>
    Task<MenuOrderSettings?> GetSettingsAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>Marca configuração nova como inserção via DbSet.</summary>
    void AddSettings(MenuOrderSettings settings);

    /// <summary>Mesas do local, rastreadas, na ordem de criação.</summary>
    Task<IReadOnlyList<MenuOrderTable>> ListTablesAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>Mesa por id, rastreada; null se não existir (quem chama confere o local).</summary>
    Task<MenuOrderTable?> GetTableAsync(Guid tableId,
        CancellationToken cancellationToken = default);

    /// <summary>Mesa ativa do local pelo hash do token do QR, rastreada; null se não casar.</summary>
    Task<MenuOrderTable?> GetActiveTableByTokenHashAsync(Guid parkingLotId,
        string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Quantas mesas o local tem (teto de 100).</summary>
    Task<int> CountTablesAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>Há mesa ativa no local? (tablesEnabled do estado público).</summary>
    Task<bool> HasActiveTableAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    void AddTable(MenuOrderTable table);

    void RemoveTable(MenuOrderTable table);

    /// <summary>
    /// Sessões de validação da conta no local ainda não expiradas,
    /// rastreadas, recentes primeiro — quem chama reconfere método,
    /// código/token atual e modo antes de aceitar o pedido.
    /// </summary>
    Task<IReadOnlyList<MenuOrderValidation>> ListValidationsAsync(
        Guid userId, Guid parkingLotId, DateTime nowUtc,
        CancellationToken cancellationToken = default);

    void AddValidation(MenuOrderValidation validation);

    /// <summary>Apaga as sessões de validação da mesa (excluir a mesa derruba quem validou nela).</summary>
    Task RemoveValidationsOfTableAsync(Guid tableId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reserva de mesa confirmada da conta no local valendo agora
    /// (início até 30 min à frente e fim ainda no futuro), somente
    /// leitura; null se não houver. É o que libera a comanda sem
    /// código/QR para quem reservou.
    /// </summary>
    Task<Reservation?> GetConfirmedReservationNowAsync(Guid userId,
        Guid parkingLotId, DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Itens do cardápio do local pelos ids, rastreados e com a linha
    /// TRAVADA até o fim da transação, em ordem de id (ordem fixa =
    /// sem deadlock entre pedidos simultâneos): é o que garante a
    /// baixa de estoque sem vender além do que há. Exige transação
    /// aberta e o lock do local já pego (ordem sempre local → itens).
    /// Item de outro local ou inexistente simplesmente não volta.
    /// </summary>
    Task<IReadOnlyList<MenuItem>> LockMenuItemsAsync(Guid parkingLotId,
        IReadOnlyCollection<Guid> menuItemIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Grupos de adicionais (com opções) dos itens dados, somente
    /// leitura — validação das escolhas e snapshot do pedido.
    /// </summary>
    Task<IReadOnlyList<MenuItemOptionGroup>> ListOptionGroupsAsync(
        IReadOnlyCollection<Guid> menuItemIds,
        CancellationToken cancellationToken = default);

    /// <summary>Local tem item pedível (disponível e preço maior que zero)?</summary>
    Task<bool> HasOrderableMenuItemAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>Pedido por id com itens, local e cliente, rastreado; null se não existir.</summary>
    Task<MenuOrder?> GetOrderAsync(Guid orderId,
        CancellationToken cancellationToken = default);

    /// <summary>Pedidos do local com itens e cliente, rastreados (fila/histórico do dono).</summary>
    Task<IReadOnlyList<MenuOrder>> ListOrdersByLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>Pedidos da conta com itens, rastreados, recentes primeiro (teto de quem chama).</summary>
    Task<IReadOnlyList<MenuOrder>> ListOrdersByUserAsync(Guid userId,
        int take, CancellationToken cancellationToken = default);

    /// <summary>Pedidos em aberto da conta no local (teto anti-spam).</summary>
    Task<int> CountOpenOrdersAsync(Guid userId, Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>Pedidos da conta no local criados desde o instante dado (teto anti-spam por hora).</summary>
    Task<int> CountOrdersSinceAsync(Guid userId, Guid parkingLotId,
        DateTime sinceUtc, CancellationToken cancellationToken = default);

    void AddOrder(MenuOrder order);

    void AddOrderItems(IEnumerable<MenuOrderItem> items);

    /// <summary>Marca adicionais do pedido (snapshot) como inserção via DbSet.</summary>
    void AddOrderItemOptions(IEnumerable<MenuOrderItemOption> options);

    /// <summary>Marca partes da divisão novas como inserção via DbSet.</summary>
    void AddSplitParts(IEnumerable<MenuOrderSplitPart> parts);

    /// <summary>Remove partes da divisão (recriar a divisão troca as não pagas).</summary>
    void RemoveSplitParts(IEnumerable<MenuOrderSplitPart> parts);

    /// <summary>
    /// Trava a linha do local até o fim da transação (mesmo lock das
    /// reservas): serializa pedidos e decisões simultâneos do mesmo
    /// local. False = local não existe. Exige transação aberta.
    /// </summary>
    Task<bool> LockLotAsync(Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Recarrega o pedido e as partes da divisão do banco no mesmo
    /// contexto (depois do lock): decisão/pagamento simultâneo relê o
    /// estado atual em vez de sobrescrever com cópia velha.
    /// </summary>
    Task ReloadOrderAsync(MenuOrder order,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Roda <paramref name="work"/> numa transação do banco (commit no
    /// fim, rollback se lançar).
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<Task<T>> work,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IClientPaymentRepository
{
    Task<IReadOnlyList<ClientPayment>> ListAsync(CancellationToken cancellationToken = default);
    Task<ClientPayment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    void Add(ClientPayment payment);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
