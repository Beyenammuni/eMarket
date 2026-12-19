namespace eMarket.Domain.AI;

public sealed class MerchantAiUsageEvent
{
    private MerchantAiUsageEvent() { }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static MerchantAiUsageEvent Create(Guid userId, DateTime createdAtUtc)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User ID is required.", nameof(userId));
        if (createdAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.", nameof(createdAtUtc));

        return new MerchantAiUsageEvent
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CreatedAtUtc = createdAtUtc
        };
    }
}
