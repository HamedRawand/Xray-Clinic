using System.ComponentModel.DataAnnotations.Schema;
using NasimXray.Shared.Enums;

namespace NasimXray.Api.Models;

public class Payment
{
    public int Id { get; set; }

    public int InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;

    // Positive for money received. A refund (IsRefund) is stored as a negative amount, so every sum of payments is
    // automatically net of refunds and each refund lands on the day the money was handed back.
    [Column(TypeName = "numeric(10,2)")]
    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    public int ReceivedById { get; set; }
    public User ReceivedBy { get; set; } = null!;

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    public bool IsRefund { get; set; }
}
