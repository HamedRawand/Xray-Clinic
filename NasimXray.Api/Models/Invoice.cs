using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NasimXray.Shared.Enums;

namespace NasimXray.Api.Models;

public class Invoice
{
    public int Id { get; set; }

    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    public List<ExamOrder> ExamOrders { get; set; } = [];

    [Column(TypeName = "numeric(10,2)")]
    public decimal Total { get; set; }

    public InvoiceStatus Status { get; set; } = InvoiceStatus.Unpaid;

    public List<Payment> Payments { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // ---- voiding (Status = Voided) ----
    // The exams leave the invoice when it is voided (they go back to "not invoiced"), so what the invoice contained is
    // kept here as JSON (a list of InvoiceLineDto) for the record and for printing / export.
    public DateTime? VoidedAt { get; set; }

    public int? VoidedById { get; set; }
    public User? VoidedBy { get; set; }

    [MaxLength(250)]
    public string? VoidReason { get; set; }

    public string? VoidedLinesJson { get; set; }

    public uint RowVersion { get; set; }
}
