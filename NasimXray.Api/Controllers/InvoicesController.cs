using System.Text.Json;
using NasimXray.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NasimXray.Api.Data;
using NasimXray.Api.Models;
using NasimXray.Api.Services;
using NasimXray.Shared.Dtos;
using NasimXray.Shared.Dtos.Billing;
using NasimXray.Shared.Enums;

namespace NasimXray.Api.Controllers;

[ApiController]
[Route("api/invoices")]
[Authorize]
public class InvoicesController(AppDbContext db, AuditService audit) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = nameof(Permission.ViewBilling))]
    public async Task<ActionResult<InvoiceListResult>> GetAll(
        [FromQuery] int? patientId, [FromQuery] string? search, [FromQuery] InvoiceStatus? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = Paging.DefaultPageSize)
    {
        var query = ApplyFilters(db.Invoices.AsNoTracking(), patientId, search, status);

        var total = await query.CountAsync();
        var (currentPage, size) = Paging.Normalize(page, pageSize, total);

        // Footer sums cover the whole filtered set, not only the visible page. A voided invoice no longer counts
        // (its payments were refunded, so they net to zero anyway).
        var counted = query.Where(i => i.Status != InvoiceStatus.Voided);
        var sumTotal = await counted.SumAsync(i => (decimal?)i.Total) ?? 0m;
        var sumPaid = await counted.SelectMany(i => i.Payments).SumAsync(p => (decimal?)p.Amount) ?? 0m;

        var list = await query
            .Include(i => i.Patient)
            .Include(i => i.VoidedBy)
            .Include(i => i.ExamOrders).ThenInclude(o => o.ExamType)
            .Include(i => i.Payments).ThenInclude(p => p.ReceivedBy)
            .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .Skip((currentPage - 1) * size).Take(size)
            .ToListAsync();

        return new InvoiceListResult
        {
            Items = list.Select(ToDto).ToList(),
            TotalCount = total,
            Page = currentPage,
            PageSize = size,
            SumTotal = sumTotal,
            SumPaid = sumPaid,
            SumBalance = sumTotal - sumPaid,
        };
    }

    // Same filters as the list, unpaged (capped): feeds the Excel export of the Invoices screen.
    [HttpGet("export")]
    [Authorize(Policy = nameof(Permission.ViewBilling))]
    public async Task<ActionResult<List<InvoiceDto>>> Export(
        [FromQuery] int? patientId, [FromQuery] string? search, [FromQuery] InvoiceStatus? status)
    {
        var list = await ApplyFilters(db.Invoices.AsNoTracking(), patientId, search, status)
            .Include(i => i.Patient)
            .Include(i => i.VoidedBy)
            .Include(i => i.ExamOrders).ThenInclude(o => o.ExamType)
            .Include(i => i.Payments).ThenInclude(p => p.ReceivedBy)
            .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .Take(ExportRowLimit)
            .ToListAsync();
        return list.Select(ToDto).ToList();
    }

    private const int ExportRowLimit = 20_000;

    private static IQueryable<Invoice> ApplyFilters(IQueryable<Invoice> query, int? patientId, string? search, InvoiceStatus? status)
    {
        if (patientId.HasValue) query = query.Where(i => i.PatientId == patientId.Value);
        if (status.HasValue) query = query.Where(i => i.Status == status.Value);

        // Search by patient name / patient ID, or by invoice number ("12" or "#12").
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var pattern = $"%{term}%";
            var invoiceId = int.TryParse(term.TrimStart('#'), out var parsed) ? parsed : -1;
            query = query.Where(i =>
                EF.Functions.ILike(i.Patient.FullName, pattern) ||
                (i.Patient.PatientCode != null && EF.Functions.ILike(i.Patient.PatientCode, pattern)) ||
                i.Id == invoiceId);
        }

        return query;
    }

    [HttpGet("{id}")]
    [Authorize(Policy = nameof(Permission.ViewBilling))]
    public async Task<ActionResult<InvoiceDto>> GetById(int id)
    {
        var invoice = await LoadInvoice(id);
        return invoice is null ? NotFound() : ToDto(invoice);
    }

    [HttpPost]
    [Authorize(Policy = nameof(Permission.ManageBilling))]
    public async Task<ActionResult<InvoiceDto>> Create(InvoiceCreateRequest request)
    {
        if (request.ExamOrderIds.Count == 0)
            return BadRequest(new { message = "Select at least one exam order to invoice." });

        var orders = await db.ExamOrders.Include(o => o.ExamType)
            .Where(o => request.ExamOrderIds.Contains(o.Id))
            .ToListAsync();

        if (orders.Count != request.ExamOrderIds.Count)
            return BadRequest(new { message = "One or more exam orders were not found." });
        if (orders.Any(o => o.PatientId != request.PatientId))
            return BadRequest(new { message = "All exam orders must belong to the same patient." });
        if (orders.Any(o => o.Status == ExamOrderStatus.Cancelled))
            return BadRequest(new { message = "A cancelled exam cannot be invoiced." });
        if (orders.Any(o => o.InvoiceId is not null))
            return BadRequest(new { message = "One or more exam orders are already invoiced." });

        var invoice = new Invoice
        {
            PatientId = request.PatientId,
            Total = orders.Sum(o => o.Price - o.DiscountAmount),
            // Nothing to collect (every exam free) = settled immediately, but still on record.
            Status = orders.Sum(o => o.Price - o.DiscountAmount) == 0 ? InvoiceStatus.Paid : InvoiceStatus.Unpaid,
        };
        db.Invoices.Add(invoice);
        foreach (var order in orders) order.Invoice = invoice;

        await db.SaveChangesAsync();
        await audit.LogAsync(User.GetUserId(), "InvoiceCreated", nameof(Invoice), invoice.Id.ToString(), Currency.Format(invoice.Total));

        return CreatedAtAction(nameof(GetById), new { id = invoice.Id }, ToDto((await LoadInvoice(invoice.Id))!));
    }

    [HttpPost("{id}/payments")]
    [Authorize(Policy = nameof(Permission.ProcessPayment))]
    public async Task<ActionResult<InvoiceDto>> RecordPayment(int id, PaymentCreateRequest request)
    {
        var invoice = await db.Invoices.Include(i => i.Payments).FirstOrDefaultAsync(i => i.Id == id);
        if (invoice is null) return NotFound();
        if (invoice.Status == InvoiceStatus.Voided) return BadRequest(new { message = "This invoice was voided, so it cannot take payments." });
        if (request.Amount <= 0) return BadRequest(new { message = "Payment amount must be greater than zero." });
        if (InputRules.Money(request.Amount, "The payment") is { } moneyProblem) return BadRequest(new { message = moneyProblem });
        if (InputRules.Method(request.Method) is { } methodProblem) return BadRequest(new { message = methodProblem });

        var alreadyPaid = invoice.Payments.Sum(p => p.Amount);
        var balance = invoice.Total - alreadyPaid;
        if (request.Amount > balance)
            return BadRequest(new { message = $"Payment exceeds the remaining balance of {Currency.Format(balance)}." });

        var payment = new Payment
        {
            InvoiceId = id,
            Amount = request.Amount,
            Method = request.Method,
            ReceivedById = User.GetUserId(),
        };
        db.Payments.Add(payment);

        var newPaid = alreadyPaid + request.Amount;
        invoice.Status = newPaid >= invoice.Total ? InvoiceStatus.Paid
            : newPaid > 0 ? InvoiceStatus.PartiallyPaid
            : InvoiceStatus.Unpaid;
        // Always write the invoice row, even when its status stays the same: the row-version check on that write is what makes
        // two simultaneous payments unable to both pass the balance check above (the second one gets a 409 instead).
        db.Entry(invoice).Property(i => i.Status).IsModified = true;

        await db.SaveChangesAsync();
        await audit.LogAsync(User.GetUserId(), "PaymentRecorded", nameof(Payment), payment.Id.ToString(), Currency.Format(request.Amount));

        return ToDto((await LoadInvoice(id))!);
    }

    // ---- voiding ------------------------------------------------------------------------------------------------------
    // Cancels an invoice after it was issued: the invoice stays on record as Voided, whatever was paid is refunded
    // (recorded as negative payments, so the day's cash figures net them), and its exams go back to "not invoiced"
    // (optionally also cancelling the ones that are still Pending / In progress). One transaction, fully audited.
    [HttpPost("{id}/void")]
    [Authorize(Policy = nameof(Permission.VoidInvoice))]
    public async Task<ActionResult<InvoiceDto>> Void(int id, InvoiceVoidRequest request)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return BadRequest(new { message = "A reason is required to void an invoice." });
        if (reason.Length > 250) return BadRequest(new { message = "The reason is too long (250 characters max)." });
        if (request.RefundMethod is { } refundMethod && InputRules.Method(refundMethod) is { } refundProblem)
            return BadRequest(new { message = refundProblem });

        await using var tx = await db.Database.BeginTransactionAsync();

        var invoice = await db.Invoices
            .Include(i => i.Payments)
            .Include(i => i.ExamOrders).ThenInclude(o => o.ExamType)
            .FirstOrDefaultAsync(i => i.Id == id);
        if (invoice is null) return NotFound();
        if (invoice.Status == InvoiceStatus.Voided) return BadRequest(new { message = "This invoice is already voided." });

        db.Entry(invoice).Property(i => i.RowVersion).OriginalValue = request.RowVersion;

        var userId = User.GetUserId();
        var now = DateTime.UtcNow;

        // 1. Refund what was paid: by default each payment method gets back what it received.
        var netPaid = invoice.Payments.Sum(p => p.Amount);
        var refunds = new List<Payment>();
        if (netPaid > 0)
        {
            var amounts = request.RefundMethod is { } single
                ? [(Method: single, Amount: netPaid)]
                : invoice.Payments.GroupBy(p => p.Method).Select(g => (Method: g.Key, Amount: g.Sum(p => p.Amount))).Where(x => x.Amount > 0).ToList();
            foreach (var (method, amount) in amounts)
            {
                var refund = new Payment { InvoiceId = invoice.Id, Amount = -amount, Method = method, ReceivedById = userId, Timestamp = now, IsRefund = true };
                refunds.Add(refund);
                db.Payments.Add(refund);
            }
        }

        // 2. Keep a copy of what the invoice contained, then release its exams.
        var lines = invoice.ExamOrders.Select(o => new InvoiceLineDto
        {
            ExamOrderId = o.Id,
            ExamNumber = o.ExamNumber,
            ExamTypeName = o.ExamType.Name,
            ListPrice = o.Price,
            DiscountAmount = o.DiscountAmount,
            DiscountReason = o.DiscountReason,
            Price = o.Price - o.DiscountAmount,
        }).ToList();
        invoice.VoidedLinesJson = JsonSerializer.Serialize(lines);

        var cancelled = new List<ExamOrder>();
        foreach (var order in invoice.ExamOrders.ToList())
        {
            order.InvoiceId = null;
            order.UpdatedAt = now;
            if (request.CancelExams && order.Status is ExamOrderStatus.Pending or ExamOrderStatus.InProgress)
            {
                var text = $"Invoice #{invoice.Id} voided: {reason}";
                order.Status = ExamOrderStatus.Cancelled;
                order.CancelReason = text.Length > 250 ? text[..250] : text;
                order.PerformedById = null;
                order.PerformedAt = null;
                cancelled.Add(order);
            }
        }
        invoice.ExamOrders.Clear();

        // 3. The invoice itself.
        invoice.Status = InvoiceStatus.Voided;
        invoice.VoidedAt = now;
        invoice.VoidedById = userId;
        invoice.VoidReason = reason;

        try
        {
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { message = "This invoice (or one of its exams) was changed by someone else. Reload and try again." });
        }

        var refundedTotal = refunds.Sum(r => -r.Amount);
        await audit.LogAsync(userId, "InvoiceVoided", nameof(Invoice), invoice.Id.ToString(),
            $"Invoice #{invoice.Id} ({Currency.Format(invoice.Total)}) voided — {reason}. Refunded {Currency.Format(refundedTotal)}; " +
            $"{lines.Count} exam(s) released, {cancelled.Count} cancelled.");
        foreach (var refund in refunds)
            await audit.LogAsync(userId, "PaymentRefunded", nameof(Payment), refund.Id.ToString(),
                $"Invoice #{invoice.Id}: {Currency.Format(-refund.Amount)} refunded ({refund.Method})");
        foreach (var order in cancelled)
            await audit.LogAsync(userId, "ExamOrderStatusChanged", nameof(ExamOrder), order.Id.ToString(),
                $"{order.ExamNumber}: cancelled with the voiding of invoice #{invoice.Id} ({reason})");

        return ToDto((await LoadInvoice(id))!);
    }

    private Task<Invoice?> LoadInvoice(int id) =>
        db.Invoices.AsNoTracking()
            .Include(i => i.Patient)
            .Include(i => i.VoidedBy)
            .Include(i => i.ExamOrders).ThenInclude(o => o.ExamType)
            .Include(i => i.Payments).ThenInclude(p => p.ReceivedBy)
            .FirstOrDefaultAsync(i => i.Id == id)!;

    internal static InvoiceDto ToDto(Invoice i)
    {
        var voided = i.Status == InvoiceStatus.Voided;
        // Payments include refunds (negative), so this is already net of what was paid back.
        var paid = i.Payments.Sum(p => p.Amount);
        return new InvoiceDto
        {
            Id = i.Id,
            PatientId = i.PatientId,
            PatientName = i.Patient.FullName,
            PatientCode = i.Patient.PatientCode,
            Total = i.Total,
            AmountPaid = paid,
            Balance = voided ? 0 : i.Total - paid,
            Status = i.Status,
            CreatedAt = i.CreatedAt,
            RowVersion = i.RowVersion,
            // A voided invoice no longer has exams: what it contained was saved when it was voided.
            Lines = voided ? ReadSavedLines(i.VoidedLinesJson) : i.ExamOrders.Select(o => new InvoiceLineDto
            {
                ExamOrderId = o.Id,
                ExamNumber = o.ExamNumber,
                ExamTypeName = o.ExamType.Name,
                ListPrice = o.Price,
                DiscountAmount = o.DiscountAmount,
                DiscountReason = o.DiscountReason,
                Price = o.Price - o.DiscountAmount,
            }).ToList(),
            Payments = i.Payments.OrderByDescending(p => p.Timestamp).ThenByDescending(p => p.Id).Select(p => new PaymentDto
            {
                Id = p.Id,
                Amount = p.Amount,
                Method = p.Method,
                ReceivedByName = p.ReceivedBy.FullName,
                Timestamp = p.Timestamp,
                IsRefund = p.IsRefund,
            }).ToList(),
            VoidedAt = i.VoidedAt,
            VoidedByName = i.VoidedBy?.FullName,
            VoidReason = i.VoidReason,
            Refunded = -i.Payments.Where(p => p.IsRefund).Sum(p => p.Amount),
        };
    }

    private static List<InvoiceLineDto> ReadSavedLines(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<InvoiceLineDto>>(json) ?? []; }
        catch (JsonException) { return []; }
    }
}
