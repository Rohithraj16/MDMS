namespace MDMS.Domain.Enums;

public enum Role
{
    EndUser,
    ZoneAdmin,
    Enterprise,
}

public enum UserStatus
{
    Active,
    Inactive
}

public enum ZoneStatus
{
    Active,
    Inactive
}

public enum MeterStatus
{
    Active,
    Inactive,
    Faulty,
    Retired
}

public enum TariffCategory
{
    Residential,
    Commercial,
    Industrial,
    Agricultural
}

public enum MeterReadingSource
{
    Automatic,
    Manual,
    Imported
}

public enum BillStatus
{
    Pending,
    Paid,
    Overdue
}

public enum PaymentMethod
{
    Upi,
    Card,
    NetBanking
}

public enum PaymentStatus
{
    Succeeded,
    Failed
}

public enum AlertSeverity
{
    Info,
    Warning,
    Critical
}

public enum AlertType
{
    HighConsumption,
    MeterOffline,
    Tampering,
    Other,
    LowConsumption,
    AbnormalFrequency,
    InactiveMeter
}

public enum AlertStatus
{
    Open,
    Acknowledged,
    Resolved
}

public enum NotificationType
{
    Billing,
    MeterAlert,
    System
}

public enum NotificationChannel
{
    InApp,
    Email,
    Sms
}

public enum AuditLogStatus
{
    Success,
    Failure
}

public enum ProfileChangeStatus
{
    Pending,
    Approved,
    Rejected
}

public enum SupportTicketCategory
{
    Billing,
    Payment,
    Meter,
    Account,
    Other
}

public enum SupportTicketStatus
{
    Open,
    InProgress,
    Resolved,
    Closed
}
