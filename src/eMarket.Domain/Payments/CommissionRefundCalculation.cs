using System.Numerics;

namespace eMarket.Domain.Payments;

/// <summary>Pure calculation for an immutable original payment line.
/// Callers must serialize reservations and reconcile pending provider outcomes
/// before using this calculation for another refund on the same line.</summary>
public static class CommissionRefundCalculation
{
    public static decimal Calculate(decimal originalGross, decimal originalCommission,
        decimal previouslyRefundedGross, decimal previouslyReversedCommission,
        decimal newRefundAmount)
    {
        static bool IsMoney(decimal value) => value == decimal.Round(value, 2, MidpointRounding.AwayFromZero);
        if (!IsMoney(originalGross) || !IsMoney(originalCommission) ||
            !IsMoney(previouslyRefundedGross) || !IsMoney(previouslyReversedCommission) ||
            !IsMoney(newRefundAmount) || originalGross <= 0m || originalCommission < 0m ||
            originalCommission > originalGross || previouslyRefundedGross < 0m ||
            previouslyRefundedGross > originalGross || previouslyReversedCommission < 0m ||
            previouslyReversedCommission > originalCommission || newRefundAmount <= 0m ||
            newRefundAmount > originalGross - previouslyRefundedGross)
            throw new ArgumentOutOfRangeException(nameof(newRefundAmount), "Invalid original or cumulative refund amounts.");

        // Divide once in integer cents. A rounded decimal ratio can move an exact
        // midpoint below half a cent.
        static BigInteger Cents(decimal value) =>
            (BigInteger)value * 100 + (BigInteger)((value % 1m) * 100m);

        decimal Target(decimal gross)
        {
            if (gross == originalGross) return originalCommission;
            var denominator = Cents(originalGross);
            var cents = BigInteger.DivRem(Cents(originalCommission) * Cents(gross), denominator, out var remainder);
            if (2 * remainder >= denominator) cents++; // AwayFromZero for non-negative money.
            return (decimal)(cents / 100) + (decimal)(cents % 100) / 100m;
        }
        if (previouslyReversedCommission != Target(previouslyRefundedGross))
            throw new InvalidOperationException("Historical commission reversal requires reconciliation.");
        var reversal = Target(previouslyRefundedGross + newRefundAmount) - previouslyReversedCommission;
        if (reversal < 0m || reversal > originalCommission - previouslyReversedCommission || reversal > newRefundAmount)
            throw new InvalidOperationException("Commission reversal violates financial invariants.");
        return reversal;
    }
}
