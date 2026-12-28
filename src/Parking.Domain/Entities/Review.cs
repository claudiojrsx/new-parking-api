using Parking.Domain.Exceptions;

namespace Parking.Domain.Entities;

/// <summary>
/// Avaliação de um visitante sobre um local (1–5 estrelas, nome de
/// exibição e comentário opcional). Conta é opcional: sem login vale a
/// regra do aparelho; logado, a avaliação ganha <see cref="UserId"/> e
/// vale uma por conta por local (índice único filtrado), editável de
/// qualquer aparelho.
///
/// Uma avaliação por aparelho por local: o front gera um token
/// aleatório guardado no aparelho e o servidor grava SÓ o hash SHA-256
/// dele (<see cref="ReviewerTokenHash"/>) — nunca o token, nunca IP ou
/// user-agent. Reenviar com o mesmo token atualiza a própria avaliação em
/// vez de duplicar (índice único ParkingLotId + ReviewerTokenHash).
///
/// Moderação do dono: ele pode ocultar/reexibir (<see cref="IsHidden"/>) e
/// responder (<see cref="OwnerResponse"/>), mas NÃO edita nota/comentário
/// do visitante nem apaga a avaliação de vez — quem apaga é o próprio
/// visitante, com o token do aparelho.
/// </summary>
public class Review
{
    private Review() { } // EF Core

    private Review(Guid parkingLotId, int rating, string authorName, string? comment,
        string reviewerTokenHash, DateTime nowUtc, Guid? userId)
    {
        Id = Guid.NewGuid();
        ParkingLotId = parkingLotId;
        Rating = rating;
        AuthorName = authorName;
        Comment = comment;
        ReviewerTokenHash = reviewerTokenHash;
        UserId = userId;
        IsHidden = false;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    /// <summary>Nota de 1 a 5 estrelas.</summary>
    public int Rating { get; private set; }
    /// <summary>Nome de exibição informado pelo visitante (2–40 caracteres).</summary>
    public string AuthorName { get; private set; } = string.Empty;
    /// <summary>Comentário opcional (até 500 caracteres).</summary>
    public string? Comment { get; private set; }
    /// <summary>Hash SHA-256 (hex) do token do aparelho. O token em si nunca é gravado.</summary>
    public string ReviewerTokenHash { get; private set; } = string.Empty;
    /// <summary>Oculta pelo dono na moderação: some do público e da média, mas continua existindo.</summary>
    public bool IsHidden { get; private set; }
    /// <summary>Resposta pública do dono (até 500 caracteres); null = sem resposta.</summary>
    public string? OwnerResponse { get; private set; }
    public DateTime? OwnerRespondedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    /// <summary>
    /// Conta autora da avaliação, quando publicada logado ou vinculada
    /// depois (merge do aparelho no login). Null = avaliação anônima, só
    /// do aparelho. O nome/e-mail da conta nunca vão para o DTO público —
    /// o público vê só o <see cref="AuthorName"/> de exibição.
    /// </summary>
    public Guid? UserId { get; private set; }

    public ParkingLot? ParkingLot { get; private set; }
    public User? User { get; private set; }

    /// <summary>True quando o visitante já editou a avaliação depois de publicar.</summary>
    public bool IsEdited => UpdatedAtUtc > CreatedAtUtc;

    public static Review Create(Guid parkingLotId, int rating, string authorName,
        string? comment, string reviewerTokenHash, DateTime nowUtc, Guid? userId = null)
    {
        if (parkingLotId == Guid.Empty)
            throw new DomainException("Estacionamento é obrigatório.");
        Validate(rating, authorName, comment);
        if (string.IsNullOrWhiteSpace(reviewerTokenHash))
            throw new DomainException("Token do aparelho é obrigatório.");

        return new Review(parkingLotId, rating, authorName.Trim(), TrimOrNull(comment),
            reviewerTokenHash, DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), userId);
    }

    /// <summary>
    /// O visitante reenviou com o mesmo token: atualiza nota/nome/comentário
    /// no lugar (marca como editada via <see cref="UpdatedAtUtc"/>). A
    /// resposta do dono e o estado de moderação não são tocados.
    /// </summary>
    public void UpdateByReviewer(int rating, string authorName, string? comment, DateTime nowUtc)
    {
        Validate(rating, authorName, comment);
        Rating = rating;
        AuthorName = authorName.Trim();
        Comment = TrimOrNull(comment);
        UpdatedAtUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Vincula a avaliação a uma conta (publicou logado depois de já ter
    /// avaliado no aparelho, ou merge no login). Quem chama confere antes
    /// que ela está sem dono — vínculo nunca é roubado de outra conta.
    /// </summary>
    public void LinkToUser(Guid userId)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Usuário é obrigatório.");
        UserId = userId;
    }

    /// <summary>
    /// Anonimiza na exclusão de conta: desvincula, troca o nome de
    /// exibição por "Visitante" e substitui o hash do token do aparelho
    /// por um novo hash aleatório (gerado por quem chama) — a nota fica
    /// para a média do local, mas ninguém mais edita/apaga nem revincula
    /// esta avaliação, nem pelo aparelho nem por uma conta nova.
    /// </summary>
    public void Anonymize(string newReviewerTokenHash)
    {
        if (string.IsNullOrWhiteSpace(newReviewerTokenHash))
            throw new DomainException("Token do aparelho é obrigatório.");
        UserId = null;
        AuthorName = "Visitante";
        ReviewerTokenHash = newReviewerTokenHash;
    }

    /// <summary>Moderação do dono: oculta ou reexibe, sem apagar nem editar o conteúdo.</summary>
    public void SetHidden(bool isHidden) => IsHidden = isHidden;

    /// <summary>Resposta do dono; texto vazio limpa a resposta e a data.</summary>
    public void SetOwnerResponse(string? response, DateTime nowUtc)
    {
        var trimmed = TrimOrNull(response);
        if (trimmed is { Length: > 500 })
            throw new DomainException("A resposta do dono deve ter no máximo 500 caracteres.");

        OwnerResponse = trimmed;
        OwnerRespondedAtUtc = trimmed is null
            ? null
            : DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
    }

    private static void Validate(int rating, string? authorName, string? comment)
    {
        if (rating is < 1 or > 5)
            throw new DomainException("A nota deve ser de 1 a 5 estrelas.");
        var name = authorName?.Trim() ?? string.Empty;
        if (name.Length < 2)
            throw new DomainException("Informe seu nome (pelo menos 2 caracteres).");
        if (name.Length > 40)
            throw new DomainException("O nome deve ter no máximo 40 caracteres.");
        if (comment?.Trim() is { Length: > 500 })
            throw new DomainException("O comentário deve ter no máximo 500 caracteres.");
    }

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
