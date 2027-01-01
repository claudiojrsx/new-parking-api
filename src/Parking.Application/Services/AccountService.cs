using Parking.Application.Common;
using Parking.Application.Dtos;
using Parking.Application.Interfaces;
using Parking.Domain.Entities;

namespace Parking.Application.Services;

/// <summary>
/// Conta da Maré (/me): a mesma conta do dono de local serve para o
/// visitante sincronizar favoritos, cupons e avaliações entre aparelhos.
/// Conta continua <b>opcional</b> — buscar, favoritar no aparelho, pegar
/// cupom e avaliar funcionam sem login, como sempre; aqui ficam perfil,
/// favoritos da conta, exportação dos dados e exclusão de conta.
///
/// Isolamento: tudo é filtrado pelo id da conta do JWT; registro de outra
/// conta responde 404 (não confirma existência) e o e-mail só aparece no
/// perfil/exportação da própria conta, nunca em DTO público.
/// </summary>
public class AccountService(
    IUserRepository users,
    IParkingLotRepository parkingLots,
    IFavoriteRepository favorites,
    ICouponRepository coupons,
    IReviewRepository reviews,
    IPasswordResetTokenRepository resetTokens,
    IPasswordHasher passwordHasher,
    IPhotoStorage photoStorage,
    CouponService couponService,
    ReviewService reviewService,
    PointsService pointsService,
    ReservationService reservationService,
    IPushSubscriptionRepository pushSubscriptions,
    AdminOptions adminOptions,
    NotificationService notificationService,
    TimeProvider timeProvider)
{
    /// <summary>Máximo de ids por chamada do merge de favoritos.</summary>
    public const int MaxMergeFavorites = 200;

    // ----- perfil -----

    /// <summary>Perfil da conta logada (GET /me). Token de conta já excluída: 401.</summary>
    public async Task<ProfileResponse> GetProfileAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        return await ToProfileAsync(user, cancellationToken);
    }

    /// <summary>Troca o nome de exibição (PATCH /me); 2 a 120 caracteres. Devolve o perfil atualizado.</summary>
    public async Task<ProfileResponse> UpdateProfileAsync(Guid userId,
        UpdateProfileRequest request, CancellationToken cancellationToken = default)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length < 2)
            throw new ValidationException("Informe seu nome (pelo menos 2 caracteres).");
        if (name.Length > 120)
            throw new ValidationException("O nome deve ter no máximo 120 caracteres.");

        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        user.Rename(name);
        await users.SaveChangesAsync(cancellationToken);
        return await ToProfileAsync(user, cancellationToken);
    }

    /// <summary>
    /// Envia/troca a foto de perfil (POST /me/avatar, multipart campo
    /// "file"): JPEG, PNG ou WebP de até 5 MB, validação real por
    /// extensão + content-type + assinatura (PhotoValidation, a mesma
    /// da galeria/cardápio — arquivo renomeado não passa; inválido é
    /// 400 em português e a foto atual fica). Salva no storage
    /// existente em chave própria de avatar (avatars/{userId}/... no
    /// S3/R2, /uploads/avatars/{userId}/... no Local), grava a URL nova
    /// e só então apaga a anterior, best-effort (falha ao apagar não
    /// desfaz a troca). Se o banco não gravar, o arquivo novo é
    /// removido para não ficar órfão. Devolve o perfil atualizado
    /// (ProfileResponse, com avatarUrl) — mesmo formato do PATCH /me.
    /// </summary>
    public async Task<ProfileResponse> UploadAvatarAsync(Guid userId,
        Stream content, string? fileName, string? contentType, long length,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var (buffered, extension) = await PhotoValidation.ValidateAsync(
            new PhotoValidation.PhotoUpload(content, fileName, contentType, length),
            cancellationToken);
        await using var _ = buffered;

        var previousAvatarUrl = user.AvatarUrl;
        var avatarUrl = await photoStorage.SaveAvatarAsync(
            user.Id, buffered, extension, cancellationToken);
        try
        {
            user.SetAvatar(avatarUrl);
            await users.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Banco não gravou: não deixa arquivo órfão no storage.
            await DeletePhotoBestEffortAsync(avatarUrl, cancellationToken);
            throw;
        }

        if (!string.Equals(previousAvatarUrl, avatarUrl, StringComparison.Ordinal))
            await DeletePhotoBestEffortAsync(previousAvatarUrl, cancellationToken);
        return await ToProfileAsync(user, cancellationToken);
    }

    /// <summary>
    /// Remove a foto de perfil (DELETE /me/avatar): avatarUrl volta a
    /// null e o arquivo sai do storage best-effort depois de gravar.
    /// Idempotente — sem foto também é sucesso. Devolve o perfil
    /// atualizado (avatarUrl null).
    /// </summary>
    public async Task<ProfileResponse> RemoveAvatarAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var previousAvatarUrl = user.AvatarUrl;
        if (previousAvatarUrl is not null)
        {
            user.ClearAvatar();
            await users.SaveChangesAsync(cancellationToken);
            await DeletePhotoBestEffortAsync(previousAvatarUrl, cancellationToken);
        }
        return await ToProfileAsync(user, cancellationToken);
    }

    /// <summary>
    /// Apaga arquivo do storage sem nunca derrubar a ação já gravada
    /// (troca/remoção de avatar, exclusão de conta): o DeleteAsync já
    /// ignora URL que não é nossa; aqui qualquer falha restante (disco,
    /// rede) também vira silêncio — no máximo fica um órfão no storage.
    /// </summary>
    private async Task DeletePhotoBestEffortAsync(string? publicUrl,
        CancellationToken cancellationToken)
    {
        try
        {
            await photoStorage.DeleteAsync(publicUrl, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Best-effort: a foto já saiu do banco/perfil.
        }
    }

    /// <summary>
    /// Troca a senha logado (POST /me/change-password): senha atual errada
    /// é 400 em português; a nova segue a política do cadastro (8 a 100).
    /// Links de recuperação pendentes morrem junto (quem trocou a senha
    /// não deixa link antigo utilizável). JWTs já emitidos continuam
    /// válidos até vencer — são stateless e expiram em horas.
    /// </summary>
    public async Task<MessageResponse> ChangePasswordAsync(Guid userId,
        ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        if (string.IsNullOrEmpty(request.CurrentPassword)
            || !passwordHasher.Verify(request.CurrentPassword, user.PasswordHash))
            throw new ValidationException("Senha atual incorreta.");
        if (request.NewPassword is null || request.NewPassword.Length is < 8 or > 100)
            throw new ValidationException("A nova senha precisa ter entre 8 e 100 caracteres.");

        var now = NowUtc();
        user.ChangePassword(passwordHasher.Hash(request.NewPassword));
        foreach (var pending in await resetTokens.ListPendingByUserAsync(
                     user.Id, cancellationToken))
            pending.Invalidate(now);
        await users.SaveChangesAsync(cancellationToken);
        return new MessageResponse("Senha alterada com sucesso.");
    }

    /// <summary>
    /// Exclui a conta de verdade (DELETE /me), com a senha atual (errada é
    /// 400). Se a conta tiver locais (incluindo desativados) e
    /// confirmDeletePlaces não vier true, é 409 com placesCount e nada é
    /// apagado. Confirmando (ou sem locais), numa transação só:
    /// <list type="bullet">
    /// <item>locais próprios são apagados fisicamente com todos os filhos
    /// (fotos, cardápio, câmeras, campanhas e os cupons pegos nelas,
    /// avaliações do local, métricas, favoritos de qualquer conta para
    /// eles) e os arquivos de foto saem do disco depois do commit;</item>
    /// <item>favoritos da conta são apagados;</item>
    /// <item>cupons vinculados são <b>desvinculados</b> (UserId null): o
    /// código já emitido continua validável no balcão, anônimo, só do
    /// aparelho — excluir a conta não quebra cupom na mão do visitante;</item>
    /// <item>avaliações próprias em locais de terceiros são
    /// <b>anonimizadas</b> (sem vínculo, nome "Visitante", hash do aparelho
    /// trocado por um aleatório): a nota fica para a média, mas ninguém
    /// mais edita/apaga/revincula;</item>
    /// <item>tokens de recuperação e a conta são apagados. O JWT antigo
    /// deixa de achar a conta (401 no /me; nos endpoints públicos vira
    /// anônimo) e o e-mail fica livre para um cadastro novo.</item>
    /// </list>
    /// </summary>
    public async Task<MessageResponse> DeleteAccountAsync(Guid userId,
        DeleteAccountRequest request, CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        if (string.IsNullOrEmpty(request.Password)
            || !passwordHasher.Verify(request.Password, user.PasswordHash))
            throw new ValidationException("Senha incorreta. A conta não foi excluída.");

        var places = await parkingLots.ListAllByOwnerAsync(user.Id, cancellationToken);
        if (places.Count > 0 && request.ConfirmDeletePlaces != true)
            throw new DeleteAccountPlacesConflictException(
                $"Sua conta tem {places.Count} local(is) cadastrado(s). Excluir a conta " +
                "apaga também esses locais e tudo que é deles (fotos, cardápio, câmeras, " +
                "campanhas e cupons). Para confirmar, envie confirmDeletePlaces: true.",
                places.Count);

        await DeleteUserAndDataAsync(user, places, cancellationToken);

        return new MessageResponse(
            "Conta excluída. Seus dados foram apagados da Maré.");
    }

    /// <summary>
    /// Núcleo da exclusão de conta, compartilhado entre a exclusão pela
    /// própria pessoa (DELETE /me, depois de senha + confirmação de
    /// locais) e a exclusão pela administração
    /// (POST /admin-api/users/{id}/delete, depois das travas do admin):
    /// uma regra só, sem duplicar. Apaga locais próprios com filhos
    /// (inclusive as reservas feitas neles por qualquer conta),
    /// desvincula cupons em locais de terceiros, anonimiza avaliações
    /// em locais de terceiros, apaga favoritos/avisos/reservas e
    /// assinaturas push da conta (cascade), tokens
    /// de recuperação (cascade) e a conta, numa transação; arquivos de
    /// foto saem do disco depois do commit. Devolve quantos locais
    /// foram apagados (auditoria do admin).
    /// </summary>
    public async Task<int> DeleteUserAndDataAsync(User user,
        CancellationToken cancellationToken = default)
    {
        var places = await parkingLots.ListAllByOwnerAsync(user.Id, cancellationToken);
        return await DeleteUserAndDataAsync(user, places, cancellationToken);
    }

    private async Task<int> DeleteUserAndDataAsync(User user,
        IReadOnlyList<ParkingLot> places, CancellationToken cancellationToken)
    {
        // Foto de perfil sai junto (best-effort, depois do commit,
        // como os arquivos dos locais): excluir a conta não deixa a
        // foto da pessoa órfã no storage.
        var photoUrls = new List<string>();
        if (user.AvatarUrl is { } avatarUrl)
            photoUrls.Add(avatarUrl);
        await users.InTransactionAsync(async () =>
        {
            // Locais próprios primeiro, apagados fisicamente com todos os
            // filhos (inclusive cupons/avaliações/favoritos ligados a
            // eles). O que sobrar vinculado à conta depois disso é de
            // locais de terceiros — é aí que desvincular/anonimizar entra,
            // sem o EF tentar atualizar linha que já foi apagada.
            foreach (var place in places)
                photoUrls.AddRange(await parkingLots.HardDeleteWithChildrenAsync(
                    place.Id, cancellationToken));

            // Cupons da conta em locais de terceiros: desvincula (o código
            // segue válido e anônimo, só do aparelho).
            foreach (var claim in await coupons.ListTrackedClaimsByUserAsync(
                         user.Id, cancellationToken))
                claim.UnlinkFromUser();

            // Avaliações da conta em locais de terceiros: anonimiza.
            foreach (var review in await reviews.ListByUserAsync(
                         user.Id, cancellationToken))
                review.Anonymize(DeviceTokenHash.Random());

            // Favoritos da conta somem (os de outras contas para os locais
            // próprios já sumiram no HardDelete de cada local).
            foreach (var favorite in await favorites.ListByUserAsync(
                         user.Id, cancellationToken))
                favorites.Remove(favorite);

            // Tokens de recuperação caem em cascata com a conta (FK), mas
            // a conta é removida explicitamente aqui: é a exclusão de
            // verdade, sem soft-delete.
            users.Remove(user);
            await users.SaveChangesAsync(cancellationToken);
        }, cancellationToken);

        // Arquivos só depois do commit: se a transação falhar, nada some
        // do storage. DeleteAsync ignora URL que não é upload nosso;
        // falha de exclusão não desfaz a conta já excluída.
        foreach (var photoUrl in photoUrls)
            await DeletePhotoBestEffortAsync(photoUrl, cancellationToken);

        return places.Count;
    }

    /// <summary>
    /// Pede (ou reenvia, depois de recusa) o acesso de dono de
    /// estabelecimento (POST /me/owner-request): visitante ("none") ou
    /// recusado ("rejected") envia os dados do estabelecimento e volta
    /// para "pending", com o motivo anterior limpo, aguardando a
    /// administração. Já pending, já approved ou conta administradora é
    /// 400 claro. Devolve o perfil atualizado.
    /// </summary>
    public async Task<ProfileResponse> RequestOwnerAccessAsync(Guid userId,
        OwnerRequestRequest request, CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        if (adminOptions.IsAdmin(user.Email))
            throw new ValidationException(
                "Sua conta é administradora da Maré e já pode cadastrar " +
                "locais — não precisa solicitar acesso de dono.");
        switch (user.OwnerAccessStatus)
        {
            case OwnerAccessStatus.Pending:
                throw new ValidationException(
                    "Sua solicitação de dono já está em análise. " +
                    "Aguarde a decisão da administração da Maré.");
            case OwnerAccessStatus.Approved:
                throw new ValidationException(
                    "Sua conta já tem acesso de dono aprovado e já pode " +
                    "cadastrar locais.");
        }

        var ownerRequest = OwnerAccess.ValidateRequest(request,
            "Informe os dados do estabelecimento (nome, tipo, cidade e " +
            "telefone) para solicitar o acesso de dono.");
        user.RequestOwnerAccess(ownerRequest.EstablishmentName,
            ownerRequest.PlaceType, ownerRequest.City, ownerRequest.Phone,
            NowUtc());
        await users.SaveChangesAsync(cancellationToken);
        // Central de alertas: pedido novo (ou reenvio após recusa)
        // avisa a administração na hora, depois do commit.
        await notificationService.NotifyAdminsOwnerRequestAsync(
            user, cancellationToken);
        return await ToProfileAsync(user, cancellationToken);
    }

    // ----- favoritos da conta -----

    /// <summary>Favoritos da conta (GET /me/favorites), mais recentes primeiro.</summary>
    public async Task<IReadOnlyList<FavoriteResponse>> ListFavoritesAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        var mine = await favorites.ListByUserAsync(userId, cancellationToken);
        return mine.Select(ToFavoriteResponse).ToList();
    }

    /// <summary>
    /// Favorita um local na conta (PUT /me/favorites/{id}), idempotente:
    /// favoritar de novo devolve o mesmo registro, sem duplicar nem mudar
    /// a data. Local inexistente é 404; local inativo é aceito (a linha
    /// fica e o card volta se ele reativar).
    /// </summary>
    public async Task<FavoriteResponse> AddFavoriteAsync(Guid userId, Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        var existing = await favorites.GetAsync(userId, parkingLotId, cancellationToken);
        if (existing is not null)
            return ToFavoriteResponse(existing);

        var lot = await parkingLots.GetByIdAsync(parkingLotId, cancellationToken)
            ?? throw new NotFoundException("Local não encontrado.");
        var favorite = UserFavorite.Create(userId, lot.Id, NowUtc());
        // Via DbSet, não só pela navegação (lição dos horários/câmeras).
        favorites.Add(favorite);
        await favorites.SaveChangesAsync(cancellationToken);
        return ToFavoriteResponse(favorite);
    }

    /// <summary>Desfavorita (DELETE /me/favorites/{id}), idempotente: não favoritado também é sucesso.</summary>
    public async Task RemoveFavoriteAsync(Guid userId, Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        var existing = await favorites.GetAsync(userId, parkingLotId, cancellationToken);
        if (existing is null)
            return;
        favorites.Remove(existing);
        await favorites.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Funde os favoritos do aparelho na conta (POST /me/favorites/merge),
    /// tipicamente no login: teto de 200 ids (acima, 400), repetidos e já
    /// favoritados não duplicam, id de local inexistente é ignorado em
    /// silêncio e local inativo entra (mesma regra do PUT). Devolve a
    /// lista final completa.
    /// </summary>
    public async Task<IReadOnlyList<FavoriteResponse>> MergeFavoritesAsync(Guid userId,
        MergeFavoritesRequest request, CancellationToken cancellationToken = default)
    {
        await GetUserOrThrowAsync(userId, cancellationToken);
        var requested = request.ParkingLotIds ?? [];
        if (requested.Count > MaxMergeFavorites)
            throw new ValidationException(
                $"No máximo {MaxMergeFavorites} favoritos por chamada de merge.");

        var distinctIds = requested.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinctIds.Count > 0)
        {
            var existingIds = (await parkingLots.ListExistingIdsAsync(
                distinctIds, cancellationToken)).ToHashSet();
            var alreadyFavorite = (await favorites.ListByUserAsync(
                    userId, cancellationToken))
                .Select(favorite => favorite.ParkingLotId).ToHashSet();
            var now = NowUtc();
            foreach (var parkingLotId in distinctIds)
            {
                if (!existingIds.Contains(parkingLotId)
                    || alreadyFavorite.Contains(parkingLotId))
                    continue;
                favorites.Add(UserFavorite.Create(userId, parkingLotId, now));
            }
            await favorites.SaveChangesAsync(cancellationToken);
        }
        return await ListFavoritesAsync(userId, cancellationToken);
    }

    // ----- exportação -----

    /// <summary>
    /// Exporta os dados da conta (GET /me/export): perfil, favoritos (id +
    /// nome do local), cupons vinculados, avaliações próprias, locais
    /// próprios (resumo), preferências de aviso, pontos de fidelidade
    /// (saldo + histórico completo), reservas da conta e assinaturas de
    /// avisos push (contagem + metadados, sem endpoint/chaves). Só da
    /// própria conta. Registros
    /// anônimos só do aparelho não entram — sem vínculo, não dá para
    /// saber que são dela.
    /// </summary>
    public async Task<AccountExportResponse> ExportAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await GetUserOrThrowAsync(userId, cancellationToken);
        var profile = await ToProfileAsync(user, cancellationToken);
        var favoriteRows = await favorites.ListByUserAsync(userId, cancellationToken);
        var places = await parkingLots.ListAllByOwnerAsync(userId, cancellationToken);
        var pushRows = await pushSubscriptions.ListByUserAsync(
            userId, cancellationToken);

        return new AccountExportResponse(
            NowUtc(),
            profile,
            favoriteRows.Select(favorite => new ExportFavoriteResponse(
                favorite.ParkingLotId,
                favorite.ParkingLot?.Name ?? string.Empty,
                AsUtc(favorite.CreatedAt))).ToList(),
            await couponService.ListMineAsync(userId, cancellationToken),
            await reviewService.ListMineAsync(userId, cancellationToken),
            places.Select(place => new ExportPlaceResponse(
                place.Id, place.Name, TypeCode(place.Type), place.Address,
                place.Neighborhood, place.PostalCode, place.IsActive,
                AsUtc(place.CreatedAt), AsUtc(place.UpdatedAt))).ToList(),
            NotificationService.ToPreferences(user),
            await pointsService.ExportAsync(user, cancellationToken),
            (await reservationService.ListMineAsync(userId, cancellationToken))
                .Items,
            new ExportPushSubscriptionsResponse(
                pushRows.Count,
                pushRows.Select(subscription =>
                    new ExportPushSubscriptionResponse(
                        subscription.UserAgent,
                        AsUtc(subscription.CreatedAtUtc),
                        AsUtc(subscription.LastUsedAtUtc))).ToList()));
    }

    // ----- internos -----

    private async Task<User> GetUserOrThrowAsync(Guid userId,
        CancellationToken cancellationToken) =>
        await users.GetByIdAsync(userId, cancellationToken)
        // JWT válido mas conta excluída: sessão não vale mais.
        ?? throw new InvalidCredentialsException(
            "Sua sessão não é mais válida. Entre novamente.");

    private async Task<ProfileResponse> ToProfileAsync(User user,
        CancellationToken cancellationToken)
    {
        // Plano efetivo + recursos liberados (admin = "multi", tudo
        // true): o front usa planFeatures para os cadeados e plan
        // para exibir. A exportação reusa este perfil, então o plano
        // vai junto nos dados exportados.
        var now = NowUtc();
        var (plan, planExpiresAtUtc) =
            PlanAccess.ProfilePlan(user, adminOptions, now);
        return new ProfileResponse(
            user.Id, user.Name, user.Email, AsUtc(user.CreatedAt),
            await parkingLots.CountByOwnerAsync(user.Id, cancellationToken),
            adminOptions.IsAdmin(user.Email),
            OwnerAccess.StatusCode(user.OwnerAccessStatus),
            OwnerAccess.CanCreatePlaces(user, adminOptions),
            OwnerAccess.ToResponse(user),
            plan, planExpiresAtUtc,
            PlanAccess.Features(user, adminOptions, now),
            user.AvatarUrl);
    }

    private static FavoriteResponse ToFavoriteResponse(UserFavorite favorite) =>
        new(favorite.ParkingLotId, AsUtc(favorite.CreatedAt));

    private static string TypeCode(PlaceType type) => type switch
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

    /// <summary>Instante como UTC para o JSON sair com Z (banco pode devolver Unspecified).</summary>
    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private DateTime NowUtc() => timeProvider.GetUtcNow().UtcDateTime;
}
