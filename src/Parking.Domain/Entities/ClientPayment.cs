namespace Parking.Domain.Entities;

/// <summary>Pagamento/cobrança manual de plano registrado pela administração.</summary>
public class ClientPayment
{
    private ClientPayment() { }
    private ClientPayment(Guid userId, AccountPlan plan, decimal amount, string method,
        string status, DateTime dueAtUtc, DateTime? paidAtUtc, int months,
        string? reference, string? notes, Guid createdByAdminId, DateTime nowUtc)
    {
        Id = Guid.NewGuid(); UserId = userId; Plan = plan; Amount = amount;
        Method = method; Status = status; DueAtUtc = dueAtUtc; PaidAtUtc = paidAtUtc;
        Months = months; Reference = reference; Notes = notes;
        CreatedByAdminId = createdByAdminId; CreatedAtUtc = nowUtc; UpdatedAtUtc = nowUtc;
    }
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public AccountPlan Plan { get; private set; }
    public decimal Amount { get; private set; }
    public string Method { get; private set; } = "pix";
    /// <summary>pending, paid ou cancelled. Atrasado é pending com vencimento passado.</summary>
    public string Status { get; private set; } = "pending";
    public DateTime DueAtUtc { get; private set; }
    public DateTime? PaidAtUtc { get; private set; }
    public int Months { get; private set; } = 1;
    public string? Reference { get; private set; }
    public string? Notes { get; private set; }
    public Guid CreatedByAdminId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public User? User { get; private set; }

    public static ClientPayment Create(Guid userId, AccountPlan plan, decimal amount,
        string method, bool paid, DateTime dueAtUtc, DateTime? paidAtUtc, int months,
        string? reference, string? notes, Guid adminId, DateTime nowUtc) =>
        new(userId, plan, amount, method, paid ? "paid" : "pending", dueAtUtc,
            paid ? paidAtUtc ?? nowUtc : null, months, reference, notes, adminId, nowUtc);

    public void MarkPaid(DateTime paidAtUtc, DateTime nowUtc)
    {
        Status = "paid"; PaidAtUtc = paidAtUtc; UpdatedAtUtc = nowUtc;
    }
    public void Cancel(DateTime nowUtc)
    {
        Status = "cancelled"; UpdatedAtUtc = nowUtc;
    }
}
