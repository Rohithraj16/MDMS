namespace MDMS.Domain.Enums;

public enum Role
{
    Enterprise,
    ZoneAdmin,
    Customer
}

public enum UserStatus
{
    Active,
    Inactive,
    Suspended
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
    Other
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

public enum AuditLogStatus
{
    Success,
    Failure
}
