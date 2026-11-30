using NasimXray.Shared.Enums;

namespace NasimXray.Shared.Dtos.Billing;

public class InvoiceLineDto
{
    public int ExamOrderId { get; set; }
    public string? ExamNumber { get; set; }
    public string ExamTypeName { get; set; } = string.Empty;
    public decimal ListPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? DiscountReason { get; set; }
    // What was actually charged for this line (ListPrice - DiscountAmount).
    public decimal Price { get; set; }
}

public class PaymentDto
{
    public int Id { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    // For a refund this is the user who paid the money back. A refund has a negative Amount.
    public string ReceivedByName { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public bool IsRefund { get; set; }
}

public class InvoiceDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public string? PatientCode { get; set; }
    // For a voided invoice Total is what it was before it was voided (it no longer counts anywhere).
    public decimal Total { get; set; }
    // Net of refunds: 0 for a voided invoice.
    public decimal AmountPaid { get; set; }
    public decimal Balance { get; set; }
    public InvoiceStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public uint RowVersion { get; set; }
    public List<InvoiceLineDto> Lines { get; set; } = [];
    public List<PaymentDto> Payments { get; set; } = [];

    // Voided invoices only.
    public bool IsVoided => Status == InvoiceStatus.Voided;
    public DateTime? VoidedAt { get; set; }
    public string? VoidedByName { get; set; }
    public string? VoidReason { get; set; }
    // What was paid back to the patient (a positive number).
    public decimal Refunded { get; set; }
}

// Voiding an invoice: cancels it, hands back what was paid and puts its exams back to "not invoiced".
public class InvoiceVoidRequest
{
    public string Reason { get; set; } = string.Empty;
    public uint RowVersion { get; set; }
    // null = refund each payment the way it was received (cash back as cash, card back as card);
    // otherwise the whole refund is paid out with this one method.
    public PaymentMethod? RefundMethod { get; set; }
    // Also cancel the exams on the invoice that are still Pending or In progress (the others stay as they are).
    public bool CancelExams { get; set; }
}

public class InvoiceCreateRequest
{
    public int PatientId { get; set; }
    public List<int> ExamOrderIds { get; set; } = [];
}

public class PaymentCreateRequest
{
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
}
