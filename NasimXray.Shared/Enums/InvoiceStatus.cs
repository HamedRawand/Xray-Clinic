namespace NasimXray.Shared.Enums;

public enum InvoiceStatus
{
    Unpaid,
    PartiallyPaid,
    Paid,
    // Cancelled after the fact (see VoidInvoice): kept on record, never counted in totals; any money received was
    // refunded. Appended last so stored values stay valid.
    Voided,
}
