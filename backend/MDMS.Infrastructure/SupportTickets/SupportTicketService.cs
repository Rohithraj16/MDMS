using System.Security.Cryptography;
using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.Notifications;
using MDMS.Application.SupportTickets;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.SupportTickets;

public sealed class SupportTicketService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    INotificationEventPublisher notificationPublisher,
    TimeProvider timeProvider) : ISupportTicketService
{
    public async Task<SupportTicketOperationResult<SupportTicketDetailsDto>> CreateAsync(
        CreateSupportTicketCommand command,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid userId)
            return new(SupportTicketOperationOutcome.Forbidden, Error: "Authentication is required.");

        var user = await dbContext.DomainUsers.AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null || !user.IsActive)
            return new(SupportTicketOperationOutcome.Forbidden, Error: "An active account is required to submit a support ticket.");

        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        if (!Enum.IsDefined(command.Category))
            errors["category"] = ["Select a valid ticket category."];
        var subject = (command.Subject ?? string.Empty).Trim();
        var description = (command.Description ?? string.Empty).Trim();
        if (subject.Length is < 3 or > 200)
            errors["subject"] = ["Subject must be between 3 and 200 characters."];
        if (description.Length is < 5 or > 4000)
            errors["description"] = ["Description must be between 5 and 4000 characters."];

        if (errors.Count > 0)
            return new(SupportTicketOperationOutcome.ValidationError, Error: "One or more ticket fields are invalid.", FieldErrors: errors);

        Guid? validatedBillId = null;
        if (command.BillId is Guid billId && billId != Guid.Empty)
        {
            var bill = await dbContext.Bills.AsNoTracking()
                .Where(b => b.Id == billId)
                .Select(b => new { b.Id, b.CustomerId })
                .SingleOrDefaultAsync(cancellationToken);
            if (bill is null || (currentUser.Role == Role.EndUser && bill.CustomerId != userId))
            {
                return new(SupportTicketOperationOutcome.ValidationError,
                    Error: "Referenced bill could not be found for your account.",
                    FieldErrors: new Dictionary<string, string[]> { ["billId"] = ["Select a valid bill from your account."] });
            }
            validatedBillId = bill.Id;
        }

        Guid? validatedPaymentId = null;
        if (command.PaymentId is Guid paymentId && paymentId != Guid.Empty)
        {
            var payment = await dbContext.Payments.AsNoTracking()
                .Where(p => p.Id == paymentId)
                .Select(p => new { p.Id, p.BillId, CustomerId = p.Bill!.CustomerId })
                .SingleOrDefaultAsync(cancellationToken);
            if (payment is null || (currentUser.Role == Role.EndUser && payment.CustomerId != userId))
            {
                return new(SupportTicketOperationOutcome.ValidationError,
                    Error: "Referenced payment could not be found for your account.",
                    FieldErrors: new Dictionary<string, string[]> { ["paymentId"] = ["Select a valid payment from your account."] });
            }
            if (validatedBillId.HasValue && payment.BillId != validatedBillId.Value)
            {
                return new(SupportTicketOperationOutcome.ValidationError,
                    Error: "Selected payment does not belong to the selected bill.",
                    FieldErrors: new Dictionary<string, string[]> { ["paymentId"] = ["Selected payment does not match the linked bill."] });
            }
            validatedPaymentId = payment.Id;
            validatedBillId ??= payment.BillId;
        }

        var now = timeProvider.GetUtcNow();
        var ticketNumber = await GenerateUniqueTicketNumberAsync(now, cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var ticket = new SupportTicket
        {
            TicketNumber = ticketNumber,
            UserId = user.Id,
            ZoneId = user.ZoneId,
            BillId = validatedBillId,
            PaymentId = validatedPaymentId,
            Category = command.Category,
            Subject = subject,
            Description = description,
            Status = SupportTicketStatus.Open,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.SupportTickets.Add(ticket);
        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "SupportTicketCreated",
            Resource = $"SupportTicket:{ticket.TicketNumber} ({ticket.Id});Category:{ticket.Category}",
            Status = AuditLogStatus.Success,
            Timestamp = now
        });

        var adminRecipientIds = await dbContext.DomainUsers.AsNoTracking()
            .Where(u => u.IsActive && u.Id != user.Id &&
                (u.Role == Role.Enterprise || (user.ZoneId.HasValue && u.Role == Role.ZoneAdmin && u.ZoneId == user.ZoneId)))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        foreach (var recipientId in adminRecipientIds)
        {
            await notificationPublisher.PublishAsync(
                recipientId,
                NotificationType.System,
                $"New support ticket {ticket.TicketNumber}",
                $"{user.Name} opened {ticket.Category} ticket '{ticket.Subject}'.",
                cancellationToken);
        }

        await notificationPublisher.PublishAsync(
            user.Id,
            NotificationType.System,
            $"Support ticket {ticket.TicketNumber} created",
            $"Your support ticket '{ticket.Subject}' has been received.",
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var details = await BuildDetailsAsync(ticket.Id, cancellationToken);
        return new(SupportTicketOperationOutcome.Success, details);
    }

    public async Task<PagedResult<SupportTicketDto>> GetPagedAsync(
        PagedQuery query,
        SupportTicketStatus? status = null,
        SupportTicketCategory? category = null,
        Guid? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var tickets = ApplyScope(dbContext.SupportTickets.AsNoTracking());
        if (status.HasValue && Enum.IsDefined(status.Value))
            tickets = tickets.Where(t => t.Status == status.Value);
        if (category.HasValue && Enum.IsDefined(category.Value))
            tickets = tickets.Where(t => t.Category == category.Value);
        if (zoneId.HasValue && currentUser.Role == Role.Enterprise)
            tickets = tickets.Where(t => t.ZoneId == zoneId.Value);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim().ToLowerInvariant();
            tickets = tickets.Where(t =>
                t.TicketNumber.ToLower().Contains(s) ||
                t.Subject.ToLower().Contains(s) ||
                t.User!.Name.ToLower().Contains(s) ||
                t.User!.Email.ToLower().Contains(s));
        }

        var totalCount = await tickets.CountAsync(cancellationToken);
        var ordered = tickets
            .OrderByDescending(t => t.UpdatedAt)
            .ThenByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize);

        var items = await ProjectQuery(ordered)
            .ToListAsync(cancellationToken);

        return new PagedResult<SupportTicketDto>(items, totalCount, page, pageSize);
    }

    public async Task<SupportTicketSummaryDto> GetSummaryAsync(
        Guid? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var tickets = ApplyScope(dbContext.SupportTickets.AsNoTracking());
        if (zoneId.HasValue && currentUser.Role == Role.Enterprise)
            tickets = tickets.Where(t => t.ZoneId == zoneId.Value);

        var grouped = await tickets
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return new SupportTicketSummaryDto(
            grouped.FirstOrDefault(x => x.Status == SupportTicketStatus.Open)?.Count ?? 0,
            grouped.FirstOrDefault(x => x.Status == SupportTicketStatus.InProgress)?.Count ?? 0,
            grouped.FirstOrDefault(x => x.Status == SupportTicketStatus.Resolved)?.Count ?? 0,
            grouped.FirstOrDefault(x => x.Status == SupportTicketStatus.Closed)?.Count ?? 0);
    }

    public async Task<SupportTicketOperationResult<SupportTicketDetailsDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var ticket = await dbContext.SupportTickets.AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
            return new(SupportTicketOperationOutcome.NotFound, Error: "Support ticket was not found.");

        if (!CanAccessTicket(ticket))
            return new(SupportTicketOperationOutcome.Forbidden, Error: "You are not authorized to view this support ticket.");

        var details = await BuildDetailsAsync(id, cancellationToken);
        return details is null
            ? new(SupportTicketOperationOutcome.NotFound, Error: "Support ticket was not found.")
            : new(SupportTicketOperationOutcome.Success, details);
    }

    public async Task<SupportTicketOperationResult<SupportTicketDetailsDto>> AddFollowUpAsync(
        Guid id,
        string note,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId)
            return new(SupportTicketOperationOutcome.Forbidden, Error: "Authentication is required.");

        var trimmedNote = (note ?? string.Empty).Trim();
        if (trimmedNote.Length is < 3 or > 1000)
        {
            return new(SupportTicketOperationOutcome.ValidationError,
                Error: "Follow-up message must be between 3 and 1000 characters.",
                FieldErrors: new Dictionary<string, string[]> { ["note"] = ["Follow-up message must be between 3 and 1000 characters."] });
        }

        var ticket = await dbContext.SupportTickets
            .SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
            return new(SupportTicketOperationOutcome.NotFound, Error: "Support ticket was not found.");
        if (!CanAccessTicket(ticket))
            return new(SupportTicketOperationOutcome.Forbidden, Error: "You are not authorized to update this support ticket.");
        if (ticket.Status == SupportTicketStatus.Closed)
            return new(SupportTicketOperationOutcome.InvalidState, Error: "Closed support tickets cannot accept new follow-up messages.");

        var now = timeProvider.GetUtcNow();
        ticket.UpdatedAt = now;
        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = actorId,
            Action = "SupportTicketFollowUp",
            Resource = $"SupportTicket:{ticket.TicketNumber} ({ticket.Id});Note:{trimmedNote}",
            Status = AuditLogStatus.Success,
            Timestamp = now
        });

        var notifyTarget = actorId == ticket.UserId ? ticket.AssignedToUserId : ticket.UserId;
        if (notifyTarget is Guid targetId && targetId != actorId)
        {
            await notificationPublisher.PublishAsync(
                targetId,
                NotificationType.System,
                $"Update on support ticket {ticket.TicketNumber}",
                $"A new note was added to ticket {ticket.TicketNumber}: {trimmedNote}",
                cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        var details = await BuildDetailsAsync(id, cancellationToken);
        return new(SupportTicketOperationOutcome.Success, details);
    }

    public async Task<SupportTicketOperationResult<SupportTicketDetailsDto>> UpdateStatusAsync(
        Guid id,
        UpdateSupportTicketStatusCommand command,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId || currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise))
            return new(SupportTicketOperationOutcome.Forbidden, Error: "Only administrators can update support ticket status.");

        if (!Enum.IsDefined(command.Status))
            return new(SupportTicketOperationOutcome.ValidationError, Error: "Invalid support ticket status.");

        var ticket = await dbContext.SupportTickets
            .SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
            return new(SupportTicketOperationOutcome.NotFound, Error: "Support ticket was not found.");

        if (!CanAdminManageTicket(ticket))
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "SupportTicketUpdateDenied",
                Resource = $"SupportTicket:{ticket.TicketNumber} ({ticket.Id})",
                Status = AuditLogStatus.Failure,
                Timestamp = timeProvider.GetUtcNow()
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            return new(SupportTicketOperationOutcome.Forbidden, Error: "You can only manage support tickets within your zone.");
        }

        var trimmedNote = string.IsNullOrWhiteSpace(command.ResolutionNote) ? null : command.ResolutionNote.Trim();
        if (command.Status is SupportTicketStatus.Resolved or SupportTicketStatus.Closed
            && string.IsNullOrWhiteSpace(trimmedNote)
            && string.IsNullOrWhiteSpace(ticket.ResolutionNote))
        {
            return new(SupportTicketOperationOutcome.ValidationError,
                Error: "A resolution note is required when resolving or closing a ticket.",
                FieldErrors: new Dictionary<string, string[]> { ["resolutionNote"] = ["Provide a resolution note."] });
        }

        if (command.AssignedToUserId is Guid assigneeId && assigneeId != Guid.Empty)
        {
            if (currentUser.Role == Role.ZoneAdmin && assigneeId != actorId)
                return new(SupportTicketOperationOutcome.Forbidden, Error: "Zone Admins can only assign tickets to themselves.");

            var assignee = await dbContext.DomainUsers.AsNoTracking()
                .SingleOrDefaultAsync(u => u.Id == assigneeId && u.IsActive, cancellationToken);
            if (assignee is null || assignee.Role is not (Role.ZoneAdmin or Role.Enterprise))
                return new(SupportTicketOperationOutcome.ValidationError, Error: "Select an active administrator to assign this ticket.");
            if (assignee.Role == Role.ZoneAdmin && ticket.ZoneId.HasValue && assignee.ZoneId != ticket.ZoneId)
                return new(SupportTicketOperationOutcome.ValidationError, Error: "Assigned Zone Admin must belong to the ticket's zone.");
            ticket.AssignedToUserId = assigneeId;
        }
        else if (ticket.AssignedToUserId is null)
        {
            ticket.AssignedToUserId = actorId;
        }

        var now = timeProvider.GetUtcNow();
        ticket.Status = command.Status;
        if (trimmedNote is not null)
            ticket.ResolutionNote = trimmedNote;
        ticket.UpdatedAt = now;
        if (command.Status is SupportTicketStatus.Resolved or SupportTicketStatus.Closed)
            ticket.ResolvedAt ??= now;
        else
            ticket.ResolvedAt = null;

        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = actorId,
            Action = $"SupportTicket{command.Status}",
            Resource = $"SupportTicket:{ticket.TicketNumber} ({ticket.Id});Status:{command.Status}" +
                       (trimmedNote is not null ? $";Note:{trimmedNote}" : string.Empty),
            Status = AuditLogStatus.Success,
            Timestamp = now
        });

        await notificationPublisher.PublishAsync(
            ticket.UserId,
            NotificationType.System,
            $"Support ticket {ticket.TicketNumber} is now {command.Status}",
            trimmedNote is null
                ? $"Your ticket '{ticket.Subject}' status changed to {command.Status}."
                : $"Your ticket '{ticket.Subject}' is {command.Status}. Note: {trimmedNote}",
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        var details = await BuildDetailsAsync(ticket.Id, cancellationToken);
        return new(SupportTicketOperationOutcome.Success, details);
    }

    private IQueryable<SupportTicket> ApplyScope(IQueryable<SupportTicket> query)
    {
        if (currentUser.Role == Role.Enterprise)
            return query;
        if (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId.HasValue)
            return query.Where(t => t.ZoneId == currentUser.ZoneId.Value || t.UserId == currentUser.UserId);
        if (currentUser.UserId is Guid userId)
            return query.Where(t => t.UserId == userId);
        return query.Where(_ => false);
    }

    private bool CanAccessTicket(SupportTicket ticket)
    {
        if (currentUser.Role == Role.Enterprise)
            return true;
        if (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId.HasValue)
            return ticket.ZoneId == currentUser.ZoneId.Value || ticket.UserId == currentUser.UserId;
        return currentUser.UserId.HasValue && ticket.UserId == currentUser.UserId.Value;
    }

    private bool CanAdminManageTicket(SupportTicket ticket)
    {
        if (currentUser.Role == Role.Enterprise)
            return true;
        if (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId.HasValue)
            return ticket.ZoneId == currentUser.ZoneId.Value;
        return false;
    }

    private async Task<SupportTicketDetailsDto?> BuildDetailsAsync(Guid id, CancellationToken cancellationToken)
    {
        var dto = await ProjectQuery(
                dbContext.SupportTickets.AsNoTracking().Where(t => t.Id == id))
            .SingleOrDefaultAsync(cancellationToken);
        if (dto is null)
            return null;

        var idToken = id.ToString();
        var history = await dbContext.AuditLogs.AsNoTracking()
            .Where(log => log.Resource.Contains(idToken))
            .OrderByDescending(log => log.Timestamp)
            .Take(25)
            .Select(log => new SupportTicketHistoryItemDto(
                log.Id,
                log.Action,
                log.Resource,
                log.User != null ? log.User.Name : "System",
                log.Timestamp))
            .ToListAsync(cancellationToken);

        return new SupportTicketDetailsDto(dto, history);
    }

    private static IQueryable<SupportTicketDto> ProjectQuery(IQueryable<SupportTicket> query) =>
        query.Select(t => new SupportTicketDto(
            t.Id,
            t.TicketNumber,
            t.UserId,
            t.User != null ? t.User.Name : string.Empty,
            t.User != null ? t.User.Email : string.Empty,
            t.ZoneId,
            t.Zone != null ? t.Zone.Name : null,
            t.BillId,
            t.Bill != null ? (DateOnly?)t.Bill.BillingMonth : null,
            t.PaymentId,
            t.Payment != null ? t.Payment.TransactionId : null,
            t.Category,
            t.Subject,
            t.Description,
            t.Status,
            t.ResolutionNote,
            t.AssignedToUserId,
            t.AssignedToUser != null ? t.AssignedToUser.Name : null,
            t.CreatedAt,
            t.UpdatedAt,
            t.ResolvedAt));

    private async Task<string> GenerateUniqueTicketNumberAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var prefix = $"TKT-{now.UtcDateTime:yyyyMMdd}";
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var suffix = RandomNumberGenerator.GetInt32(1000, 9999);
            var candidate = $"{prefix}-{suffix}";
            if (!await dbContext.SupportTickets.AsNoTracking().AnyAsync(t => t.TicketNumber == candidate, cancellationToken))
                return candidate;
        }

        return $"{prefix}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    }
}
