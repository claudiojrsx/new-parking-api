using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Avaliações dos usuários: visitante avalia sem login (nota, nome de
/// exibição e comentário opcional), uma por aparelho por local. Conta é
/// opcional: logado, a avaliação vincula na conta (uma por conta por
/// local, de qualquer aparelho; nome de exibição padrão é o nome da
/// conta) e o merge no login vincula as avaliações anônimas do aparelho.
///
/// Privacidade: o front gera um token aleatório guardado no aparelho e o
/// envia a cada escrita; aqui só o hash SHA-256 dele é gravado — nunca o
/// token, nunca IP ou user-agent. Reenviar com o mesmo token atualiza a
/// própria avaliação; apagar a própria também é com o token (ou logado,
/// pela conta). E-mail da conta nunca aparece em DTO público.
///
/// Moderação: o dono pode ocultar/reexibir e responder, mas não edita
/// nota/comentário do visitante nem apaga a avaliação de vez. Oculta some
/// do público e da média, mas continua existindo (e o visitante ainda pode
/// editar/apagar a dele).
/// </summary>
public class ReviewService(
    IParkingLotRepository parkingLots,
    IReviewRepository reviews,
    IUserRepository users,
    TimeProvider timeProvider)
{
    /// <summary>Resultado de publicar: a avaliação e se ela nasceu agora (201) ou foi editada (200).</summary>
    public record UpsertResult(ReviewResponse Review, bool Created);

    private const int MaxPageSize = 50;

    // ----- visitante (sem login) -----

    /// <summary>
    /// Publica ou atualiza a avaliação num local ativo. Sem login, é a
    /// regra de sempre: token do aparelho obrigatório, uma por aparelho
    /// por local, reenviar atualiza. Com login (JWT opcional no endpoint
    /// público), vincula na conta e vale <b>uma por conta por local</b>:
    /// reenviar de outro aparelho/token atualiza a mesma avaliação; se o
    /// aparelho já tinha uma anônima, ela é vinculada e atualizada (não
    /// nasce uma segunda); se a avaliação deste aparelho já é de outra
    /// conta, é 409 (vínculo nunca é roubado). Logado, o nome de exibição
    /// é opcional (padrão: nome da conta, cortado em 40 caracteres) e o
    /// token do aparelho também (sem token, a coluna guarda um hash
    /// aleatório que ninguém conhece). Token JWT de conta já excluída é
    /// tratado como anônimo. Avaliar o próprio local continua permitido,
    /// como sempre foi (sem login já dava; a moderação é a mesma).
    /// Lote inexistente/inativo é 404; nota/nome/comentário/token
    /// inválidos são 400 em português.
    /// </summary>
    public async Task<UpsertResult> UpsertAsync(Guid parkingLotId, UpsertReviewRequest request,
        Guid? userId = null, CancellationToken cancellationToken = default)
    {
        var account = userId is { } id
            ? await users.GetByIdAsync(id, cancellationToken)
            : null;
        var tokenHash = account is null
            ? HashReviewerToken(request.ReviewerToken)
            : DeviceTokenHash.TryHash(request.ReviewerToken);
        var authorName = string.IsNullOrWhiteSpace(request.AuthorName) && account is not null
            ? Truncate(account.Name.Trim(), 40)
            : request.AuthorName;
        ValidateReview(request.Rating, authorName, request.Comment);
        await GetActiveLotOrThrowAsync(parkingLotId, cancellationToken);

        var now = NowUtc();
        // Uma por conta: já avaliou logado, atualiza a mesma avaliação
        // (o hash do aparelho original fica; quem identifica é a conta).
        if (account is not null)
        {
            var byAccount = await reviews.GetByLotAndUserAsync(
                parkingLotId, account.Id, cancellationToken);
            if (byAccount is not null)
            {
                byAccount.UpdateByReviewer(request.Rating, authorName!,
                    request.Comment, now);
                await reviews.SaveChangesAsync(cancellationToken);
                return new UpsertResult(ToResponse(byAccount, account.AvatarUrl), Created: false);
            }
        }

        if (tokenHash is not null)
        {
            var existing = await reviews.GetByLotAndTokenHashAsync(
                parkingLotId, tokenHash, cancellationToken);
            if (existing is not null)
            {
                if (account is not null)
                {
                    if (existing.UserId is { } existingOwner
                        && existingOwner != account.Id)
                        throw new ConflictException(
                            "Este aparelho já avaliou este local com outra conta. " +
                            "Entre com aquela conta para editar a avaliação.");
                    if (existing.UserId is null)
                        existing.LinkToUser(account.Id);
                }
                existing.UpdateByReviewer(request.Rating, authorName!,
                    request.Comment, now);
                await reviews.SaveChangesAsync(cancellationToken);
                return new UpsertResult(ToResponse(existing, account?.AvatarUrl), Created: false);
            }
        }

        var review = Review.Create(parkingLotId, request.Rating, authorName!,
            request.Comment, tokenHash ?? DeviceTokenHash.Random(), now, account?.Id);
        await reviews.AddAsync(review, cancellationToken);
        await reviews.SaveChangesAsync(cancellationToken);
        return new UpsertResult(ToResponse(review, account?.AvatarUrl), Created: true);
    }

    /// <summary>
    /// A avaliação do próprio aparelho (para o "você já avaliou"); logado,
    /// a da conta tem preferência e o token é dispensável. 404 se ainda
    /// não avaliou.
    /// </summary>
    public async Task<ReviewResponse> GetMineAsync(Guid parkingLotId, string? reviewerToken,
        Guid? userId = null, CancellationToken cancellationToken = default)
    {
        var review = await FindMineAsync(parkingLotId, reviewerToken, userId,
            cancellationToken);
        return ToResponse(review);
    }

    /// <summary>
    /// Apaga a avaliação do próprio aparelho; logado, apaga a da conta
    /// (token dispensável). 404 se não houver uma.
    /// </summary>
    public async Task DeleteMineAsync(Guid parkingLotId, string? reviewerToken,
        Guid? userId = null, CancellationToken cancellationToken = default)
    {
        var review = await FindMineAsync(parkingLotId, reviewerToken, userId,
            cancellationToken);
        reviews.Remove(review);
        await reviews.SaveChangesAsync(cancellationToken);
    }

    private async Task<Review> FindMineAsync(Guid parkingLotId, string? reviewerToken,
        Guid? userId, CancellationToken cancellationToken)
    {
        var account = userId is { } id
            ? await users.GetByIdAsync(id, cancellationToken)
            : null;
        var tokenHash = account is null
            ? HashReviewerToken(reviewerToken)
            : DeviceTokenHash.TryHash(reviewerToken);
        await GetActiveLotOrThrowAsync(parkingLotId, cancellationToken);

        if (account is not null
            && await reviews.GetByLotAndUserAsync(parkingLotId, account.Id,
                cancellationToken) is { } byAccount)
            return byAccount;
        if (tokenHash is not null
            && await reviews.GetByLotAndTokenHashAsync(parkingLotId, tokenHash,
                cancellationToken) is { } byDevice
            // Logado não enxerga/apaga avaliação de outra conta pelo
            // aparelho; anônimo continua como sempre foi.
            && (account is null || byDevice.UserId is null
                || byDevice.UserId == account.Id))
            return byDevice;
        throw new NotFoundException("Você ainda não avaliou este local.");
    }

    // ----- conta do visitante (autenticado, /me) -----

    /// <summary>
    /// Avaliações da conta (GET /me/reviews), mais recentes primeiro, com
    /// o nome do local — incluindo as ocultas pela moderação (isHidden).
    /// </summary>
    public async Task<IReadOnlyList<MyReviewResponse>> ListMineAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        var mine = await reviews.ListByUserAsync(userId, cancellationToken);
        return mine.Select(review => ToMyResponse(review)).ToList();
    }

    /// <summary>
    /// Edita a própria avaliação (PATCH /me/reviews/{id}): campo
    /// omitido/null não mexe, comentário vazio limpa. Avaliação alheia,
    /// anônima ou inexistente é 404 (não confirma existência). O dono do
    /// local continua sem editar nota alheia — isto aqui é o autor.
    /// </summary>
    public async Task<MyReviewResponse> UpdateMineAsync(Guid userId, Guid reviewId,
        UpdateMyReviewRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Rating is null && request.AuthorName is null
            && request.Comment is null)
            throw new ValidationException(
                "Informe ao menos um campo para editar (rating, authorName ou comment).");

        var review = await GetOwnedReviewOrThrowAsync(userId, reviewId, cancellationToken);
        var rating = request.Rating ?? review.Rating;
        var authorName = request.AuthorName ?? review.AuthorName;
        var comment = request.Comment ?? review.Comment;
        ValidateReview(rating, authorName, comment);
        review.UpdateByReviewer(rating, authorName, comment, NowUtc());
        await reviews.SaveChangesAsync(cancellationToken);
        return ToMyResponse(review);
    }

    /// <summary>Apaga a própria avaliação (DELETE /me/reviews/{id}). Alheia/anônima/inexistente: 404.</summary>
    public async Task DeleteMineByIdAsync(Guid userId, Guid reviewId,
        CancellationToken cancellationToken = default)
    {
        var review = await GetOwnedReviewOrThrowAsync(userId, reviewId, cancellationToken);
        reviews.Remove(review);
        await reviews.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Funde as avaliações do aparelho na conta (POST /me/reviews/merge),
    /// pelo token do aparelho: vincula as que estão sem dono e ignora as
    /// que já são da conta ou de outra conta (nunca rouba). Conflito — a
    /// conta já avaliou o local e o aparelho tem outra anônima: fica a da
    /// conta e a duplicada anônima é <b>apagada</b> (uma pessoa, uma
    /// avaliação por local; não vale duas notas na média). Devolve a
    /// lista final da conta, como o GET /me/reviews.
    /// </summary>
    public async Task<IReadOnlyList<MyReviewResponse>> MergeDeviceAsync(
        Guid userId, MergeDeviceRequest request,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = DeviceTokenHash.Hash(request.DeviceToken,
            "Token do aparelho inválido: envie o deviceToken gerado pelo aplicativo.");

        var deviceReviews = await reviews.ListByTokenHashAsync(
            tokenHash, cancellationToken);
        foreach (var review in deviceReviews)
        {
            if (review.UserId is not null)
                continue; // já é da conta ou de outra: nunca rouba
            var accountReview = await reviews.GetByLotAndUserAsync(
                review.ParkingLotId, userId, cancellationToken);
            if (accountReview is null)
                review.LinkToUser(userId);
            else
                reviews.Remove(review); // duplicada: fica a da conta
        }
        await reviews.SaveChangesAsync(cancellationToken);
        return await ListMineAsync(userId, cancellationToken);
    }

    private async Task<Review> GetOwnedReviewOrThrowAsync(Guid userId, Guid reviewId,
        CancellationToken cancellationToken)
    {
        var review = await reviews.GetByIdWithLotAsync(reviewId, cancellationToken);
        // 404 também quando é de outra conta ou anônima: não confirma a existência.
        if (review is null || review.UserId != userId)
            throw new NotFoundException("Avaliação não encontrada.");
        return review;
    }

    /// <summary>
    /// Avaliações visíveis do lote (mais recentes primeiro), com média e
    /// distribuição das visíveis. Lote inexistente/inativo é 404.
    /// </summary>
    public async Task<ParkingLotReviewsResponse> ListPublicAsync(Guid parkingLotId,
        int page, int pageSize, CancellationToken cancellationToken = default)
    {
        await GetActiveLotOrThrowAsync(parkingLotId, cancellationToken);
        return await ListAsync(parkingLotId, onlyVisible: true, page, pageSize,
            cancellationToken);
    }

    // ----- dono (autenticado) -----

    /// <summary>
    /// Todas as avaliações do lote do dono, incluindo as ocultas (marcadas
    /// com isHidden). Média/distribuição continuam só das visíveis.
    /// Outro dono recebe 404.
    /// </summary>
    public async Task<ParkingLotReviewsResponse> ListForOwnerAsync(Guid ownerId,
        Guid parkingLotId, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        await GetOwnedLotOrThrowAsync(ownerId, parkingLotId, cancellationToken);
        return await ListAsync(parkingLotId, onlyVisible: false, page, pageSize,
            cancellationToken);
    }

    /// <summary>
    /// Moderação do dono: ocultar/reexibir e/ou responder (resposta vazia
    /// limpa). Não edita nota/comentário nem apaga. Outro dono recebe 404.
    /// </summary>
    public async Task<ReviewResponse> ModerateAsync(Guid ownerId, Guid parkingLotId,
        Guid reviewId, ModerateReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.IsHidden is null && request.OwnerResponse is null)
            throw new ValidationException(
                "Informe isHidden (ocultar/reexibir) e/ou ownerResponse (responder; vazio limpa).");
        if (request.OwnerResponse?.Trim() is { Length: > 500 })
            throw new ValidationException("A resposta do dono deve ter no máximo 500 caracteres.");

        await GetOwnedLotOrThrowAsync(ownerId, parkingLotId, cancellationToken);

        var review = await reviews.GetByIdAsync(reviewId, cancellationToken);
        if (review is null || review.ParkingLotId != parkingLotId)
            throw new NotFoundException("Avaliação não encontrada.");

        if (request.IsHidden is { } isHidden)
            review.SetHidden(isHidden);
        if (request.OwnerResponse is not null)
            review.SetOwnerResponse(request.OwnerResponse, NowUtc());

        await reviews.SaveChangesAsync(cancellationToken);
        return ToResponse(review);
    }

    // ----- internos -----

    private async Task<ParkingLotReviewsResponse> ListAsync(Guid parkingLotId,
        bool onlyVisible, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (page < 1)
            throw new ValidationException("A página (page) deve ser 1 ou maior.");
        if (pageSize < 1 || pageSize > MaxPageSize)
            throw new ValidationException(
                $"O tamanho da página (pageSize) deve ser de 1 a {MaxPageSize}.");

        var (visible, hidden, distribution) =
            await reviews.CountByLotAsync(parkingLotId, cancellationToken);
        var total = onlyVisible ? visible : visible + hidden;
        var items = await reviews.ListByLotAsync(
            parkingLotId, onlyVisible, (page - 1) * pageSize, pageSize, cancellationToken);

        var weightedSum = distribution.Sum(entry => entry.Key * entry.Value);
        return new ParkingLotReviewsResponse(
            parkingLotId,
            visible == 0 ? null : Math.Round((double)weightedSum / visible, 1),
            visible,
            onlyVisible ? 0 : hidden,
            total,
            // Distribuição de 5 para 1, como as barras da tela mostram.
            Enumerable.Range(1, 5).Reverse()
                .Select(rating => new RatingDistributionItemResponse(
                    rating, distribution.GetValueOrDefault(rating)))
                .ToList(),
            page,
            pageSize,
            total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize),
            items.Select(review => ToResponse(review)).ToList());
    }

    private async Task GetActiveLotOrThrowAsync(Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetActiveByIdAsync(parkingLotId, cancellationToken);
        if (lot is null)
            throw new NotFoundException("Local não encontrado.");
    }

    private async Task GetOwnedLotOrThrowAsync(Guid ownerId, Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        var lot = await parkingLots.GetByIdAsync(parkingLotId, cancellationToken);
        // 404 também quando é de outro dono: não confirma a existência.
        if (lot is null || !lot.IsActive || lot.OwnerId != ownerId)
            throw new NotFoundException("Local não encontrado.");
    }

    private static void ValidateReview(int rating, string? authorName, string? comment)
    {
        if (rating is < 1 or > 5)
            throw new ValidationException("A nota deve ser de 1 a 5 estrelas.");
        var name = authorName?.Trim() ?? string.Empty;
        if (name.Length < 2)
            throw new ValidationException("Informe seu nome (pelo menos 2 caracteres).");
        if (name.Length > 40)
            throw new ValidationException("O nome deve ter no máximo 40 caracteres.");
        if (comment?.Trim() is { Length: > 500 })
            throw new ValidationException("O comentário deve ter no máximo 500 caracteres.");
    }

    private static string HashReviewerToken(string? reviewerToken) =>
        DeviceTokenHash.Hash(reviewerToken,
            "Token do aparelho (reviewerToken) inválido: envie o token gerado pelo aplicativo.");

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength].TrimEnd();

    private static MyReviewResponse ToMyResponse(Review review) => new(
        review.Id, review.ParkingLotId, review.ParkingLot?.Name ?? string.Empty,
        review.Rating, review.AuthorName, review.Comment,
        review.OwnerResponse, review.OwnerRespondedAtUtc, review.IsHidden,
        review.IsEdited, review.CreatedAtUtc, review.UpdatedAtUtc,
        review.User?.AvatarUrl);

    /// <summary>
    /// DTO público/do dono. AuthorAvatarUrl vem da conta autora
    /// (navegação User carregada pelo repositório; no upsert, da conta
    /// logada, pois a navegação pode não estar populada) e é null
    /// para avaliação anônima ou conta sem foto.
    /// </summary>
    private static ReviewResponse ToResponse(Review review,
        string? authorAvatarUrl = null) => new(
        review.Id, review.ParkingLotId, review.Rating, review.AuthorName, review.Comment,
        review.OwnerResponse, review.OwnerRespondedAtUtc, review.IsHidden, review.IsEdited,
        review.CreatedAtUtc, review.UpdatedAtUtc,
        review.UserId is null ? null : authorAvatarUrl ?? review.User?.AvatarUrl);

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
