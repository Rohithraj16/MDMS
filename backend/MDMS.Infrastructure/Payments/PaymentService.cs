using System.Globalization;
using MDMS.Application.Bills;
using MDMS.Application.Common;
using MDMS.Application.Notifications;
using MDMS.Application.Payments;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Payments;

public sealed class PaymentService(
    ApplicationDbContext dbContext,
    IPaymentGateway gateway,
    TimeProvider timeProvider,
    INotificationEventPublisher notificationPublisher) : IPaymentService
{
    public PaymentService(ApplicationDbContext dbContext, IPaymentGateway gateway, TimeProvider timeProvider)
        : this(dbContext, gateway, timeProvider, new Notifications.NotificationEventPublisher(dbContext, timeProvider))
    {
    }

    public Task<PaymentOutcomeDto> PayAsync(
        Guid billId,
        Guid customerId,
        PaymentMethod method,
        CancellationToken cancellationToken = default) =>
        PayAsync(billId, customerId, method, PaymentSimulationMode.Default, cancellationToken);

    public async Task<PaymentOutcomeDto> PayAsync(
        Guid billId,
        Guid customerId,
        PaymentMethod method,
        PaymentSimulationMode simulationMode,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(method))
            throw new InvalidPagedQueryException("method", "Select UPI, card or net banking.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (dbContext.Database.IsNpgsql())
        {
            var lockKey = BitConverter.ToInt32(billId.ToByteArray(), 0);
            await dbContext.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0}, {1})", new object[] { 1296323404, lockKey }, cancellationToken);
        }

        var bill = await dbContext.Bills.Include(item => item.Days)
            .Include(item => item.Meter)
            .SingleOrDefaultAsync(item => item.Id == billId && item.CustomerId == customerId, cancellationToken);
        if (bill is null)
            throw new KeyNotFoundException("The bill was not found for this customer.");
        if (bill.Status == BillStatus.Paid)
            return new PaymentOutcomeDto(false, "This bill has already been paid.", string.Empty, null);

        var now = timeProvider.GetUtcNow();
        var overduePendingLateFee = bill.DueDate < DateOnly.FromDateTime(now.UtcDateTime) && bill.LateFee == 0m
            ? OfficialTariff.LateFee
            : 0m;
        var chargeAmount = overduePendingLateFee > 0m
            ? decimal.Round(bill.Amount + overduePendingLateFee, 2, MidpointRounding.AwayFromZero)
            : bill.Amount;

        var gatewayResult = await gateway.ProcessAsync(method, simulationMode, cancellationToken);
        var payment = new Payment
        {
            BillId = bill.Id,
            Amount = chargeAmount,
            Method = method,
            Status = gatewayResult.Succeeded ? PaymentStatus.Succeeded : PaymentStatus.Failed,
            TransactionId = gatewayResult.TransactionId,
            CreatedAt = now
        };
        dbContext.Payments.Add(payment);

        if (gatewayResult.Succeeded)
        {
            if (overduePendingLateFee > 0m)
            {
                bill.LateFee = overduePendingLateFee;
                bill.Amount = chargeAmount;
                if (bill.Days.Count > 0)
                    bill.Days.OrderBy(day => day.Date).Last().Cost += bill.LateFee;
            }

            bill.Status = BillStatus.Paid;
            bill.PaidOn = now;

            var currency = await GetCurrencyAsync(cancellationToken);
            await notificationPublisher.PublishAsync(customerId, NotificationType.Billing,
                "Electricity bill payment received",
                $"Payment of {currency} {bill.Amount.ToString("0.00", CultureInfo.InvariantCulture)} for your {bill.BillingMonth:MMMM yyyy} bill succeeded.",
                cancellationToken);
        }

        if (await dbContext.DomainUsers.AnyAsync(user => user.Id == customerId, cancellationToken))
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = customerId,
                Action = gatewayResult.Succeeded ? "PaymentSucceeded" : "PaymentFailed",
                Resource = $"Payment:{gatewayResult.TransactionId};Bill:{bill.Id};Amount:{chargeAmount.ToString("0.00", CultureInfo.InvariantCulture)};Method:{method}",
                Status = gatewayResult.Succeeded ? AuditLogStatus.Success : AuditLogStatus.Failure,
                Timestamp = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var history = ToHistory(payment, bill.BillingMonth);
        return new PaymentOutcomeDto(
            gatewayResult.Succeeded,
            gatewayResult.Succeeded ? "Payment completed successfully." : "Payment failed. No amount was collected. You can retry this bill.",
            gatewayResult.TransactionId,
            history);
    }

    public Task<PagedResult<PaymentHistoryItemDto>> GetHistoryAsync(
        Guid customerId,
        PagedQuery query,
        CancellationToken cancellationToken = default) =>
        GetHistoryAsync(customerId, query, null, null, cancellationToken);

    public async Task<PagedResult<PaymentHistoryItemDto>> GetHistoryAsync(
        Guid customerId,
        PagedQuery query,
        PaymentStatus? status,
        PaymentMethod? method,
        CancellationToken cancellationToken = default)
    {
        if (status.HasValue && !Enum.IsDefined(status.Value))
            throw new InvalidPagedQueryException("status", "status is not a supported payment status.");
        if (method.HasValue && !Enum.IsDefined(method.Value))
            throw new InvalidPagedQueryException("method", "method is not a supported payment method.");

        var payments = dbContext.Payments.AsNoTracking()
            .Where(payment => payment.Bill!.CustomerId == customerId);
        if (status.HasValue)
            payments = payments.Where(payment => payment.Status == status.Value);
        if (method.HasValue)
            payments = payments.Where(payment => payment.Method == method.Value);

        var total = await payments.CountAsync(cancellationToken);
        var items = await payments.OrderByDescending(payment => payment.CreatedAt)
            .ThenByDescending(payment => payment.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(payment => new PaymentHistoryItemDto(
                payment.Id, payment.BillId, payment.Bill!.BillingMonth, payment.Amount,
                payment.Method, payment.Status, payment.TransactionId, payment.CreatedAt))
            .ToListAsync(cancellationToken);
        return new PagedResult<PaymentHistoryItemDto>(items, total, query.Page, query.PageSize);
    }

    public async Task<PaymentReceiptDto?> GetReceiptAsync(
        Guid paymentId,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var currency = await GetCurrencyAsync(cancellationToken);
        return await dbContext.Payments.AsNoTracking()
            .Where(payment => payment.Id == paymentId && payment.Status == PaymentStatus.Succeeded && payment.Bill!.CustomerId == customerId)
            .Select(payment => new PaymentReceiptDto(
                payment.Id,
                payment.BillId,
                customerId,
                payment.Bill!.Customer!.Name,
                payment.Bill.Meter == null ? null : payment.Bill.Meter.MeterNumber,
                payment.Bill.BillingMonth,
                payment.Amount,
                payment.Method,
                payment.TransactionId,
                payment.CreatedAt,
                payment.Bill.EnergyCharge,
                payment.Bill.FixedCharge,
                payment.Bill.Tax,
                payment.Bill.LateFee,
                currency))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<string> GetCurrencyAsync(CancellationToken cancellationToken)
    {
        var configured = await dbContext.EnterpriseSettings.AsNoTracking()
            .Where(s => s.Key == "BillingCurrency")
            .Select(s => s.Value)
            .SingleOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(configured) ? "INR" : configured.Trim().ToUpperInvariant();
    }

    private static PaymentHistoryItemDto ToHistory(Payment payment, DateOnly billingMonth) => new(
        payment.Id, payment.BillId, billingMonth, payment.Amount, payment.Method,
        payment.Status, payment.TransactionId, payment.CreatedAt);
}
