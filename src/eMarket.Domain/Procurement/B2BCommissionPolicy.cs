using eMarket.Domain.Identity;

namespace eMarket.Domain.Procurement;

public sealed class B2BCommissionPolicy
{
    private B2BCommissionPolicy() { }

    private B2BCommissionPolicy(Guid id, decimal rate, Guid createdByUserId, DateTime nowUtc)
    {
        Id = id;
        Rate = rate;
        CreatedByUserId = UserId.Create(createdByUserId);
        EffectiveFromUtc = nowUtc;
        CreatedAtUtc = nowUtc;
        IsActive = true;
    }

    public Guid Id { get; private set; }
    public decimal Rate { get; private set; }
    public UserId CreatedByUserId { get; private set; } = default!;
    public DateTime EffectiveFromUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public bool IsActive { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static B2BCommissionPolicy Create(decimal rate, Guid createdByUserId, DateTime nowUtc)
    {
        if (rate < 0 || rate > 100)
            throw new ArgumentOutOfRangeException(nameof(rate), "Commission rate must be between 0 and 100.");
        if (createdByUserId == Guid.Empty)
            throw new ArgumentException("The administrator user ID is required.", nameof(createdByUserId));
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.", nameof(nowUtc));
        return new B2BCommissionPolicy(Guid.NewGuid(), rate, createdByUserId, nowUtc);
    }

    public void Deactivate(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.", nameof(nowUtc));
        IsActive = false;
    }
}
