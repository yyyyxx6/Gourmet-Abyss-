using System;
using System.Collections.Generic;

/// <summary>Uncollected payments, in payment order. Partial collection preserves each unpaid remainder.</summary>
public sealed class RestaurantPaymentPile
{
    private readonly LinkedList<int> payments = new LinkedList<int>();
    public long TotalGold { get; private set; }
    public int PaymentCount => payments.Count;

    public bool AddPayment(int amount)
    {
        if (amount <= 0 || TotalGold > long.MaxValue - amount) return false;
        payments.AddLast(amount);
        TotalGold += amount;
        return true;
    }

    public void Take(int credited)
    {
        if (credited < 0 || credited > TotalGold) throw new ArgumentOutOfRangeException(nameof(credited));
        TotalGold -= credited;
        int remaining = credited;
        while (remaining > 0)
        {
            int taken = Math.Min(remaining, payments.First.Value);
            payments.First.Value -= taken;
            remaining -= taken;
            if (payments.First.Value == 0) payments.RemoveFirst();
        }
    }

    public int GetTier(int mediumPayments, int largePayments) =>
        PaymentCount >= Math.Max((long)Math.Max(2, mediumPayments) + 1, largePayments) ? 3 :
        PaymentCount >= Math.Max(2, mediumPayments) ? 2 : 1;
}
