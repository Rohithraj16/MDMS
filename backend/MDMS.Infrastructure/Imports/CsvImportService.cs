using System.Globalization;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.Imports;
using MDMS.Application.Security;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Imports;

public sealed partial class CsvImportService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    UserManager<ApplicationUser>? userManager = null,
    RoleManager<IdentityRole<Guid>>? roleManager = null) : ICsvImportService
{
    public const string PolicyName = "AllOrNothing";
    private const long MaxFileSizeBytes = 2 * 1024 * 1024;
    private const int MaxRowCount = 1000;

    [GeneratedRegex(@"^\+?[0-9\s()-]{7,20}$")]
    private static partial Regex PhoneRegex();

    public async Task<CustomerImportPreviewDto> PreviewCustomersAsync(
        string fileName,
        long fileSizeBytes,
        Stream csvStream,
        CancellationToken cancellationToken = default)
    {
        EnsureCustomerImporterAuthorized();
        var fileErrors = ValidateFileMetadata(fileName, fileSizeBytes);
        if (fileErrors.Count > 0)
        {
            return new CustomerImportPreviewDto(false, PolicyName, 0, 0, 0, fileErrors, []);
        }

        var parsed = await ParseCsvAsync(csvStream, cancellationToken);
        if (parsed.Errors.Count > 0)
        {
            return new CustomerImportPreviewDto(false, PolicyName, 0, 0, 0, parsed.Errors, []);
        }

        var headers = MapHeaders(parsed.Headers);
        if (!headers.ContainsKey("name") || !headers.ContainsKey("email") || !headers.ContainsKey("phone"))
        {
            return new CustomerImportPreviewDto(
                false,
                PolicyName,
                0,
                0,
                0,
                ["CSV must include required columns: Name, Email, Phone."],
                []);
        }

        if (currentUser.Role == Role.Enterprise && !headers.ContainsKey("zonename"))
        {
            return new CustomerImportPreviewDto(
                false,
                PolicyName,
                0,
                0,
                0,
                ["Enterprise customer import requires a ZoneName column."],
                []);
        }

        var inputs = parsed.Rows.Select(row => new CustomerImportRowInput(
            row.RowNumber,
            GetCell(row.Values, headers, "name"),
            GetCell(row.Values, headers, "email"),
            GetCell(row.Values, headers, "phone"),
            headers.TryGetValue("zonename", out var zoneIndex) ? GetCellAt(row.Values, zoneIndex) : null)).ToList();

        return await ValidateCustomerRowsAsync(inputs, cancellationToken);
    }

    public async Task<CsvImportCommitResultDto> ConfirmCustomersAsync(
        CustomerImportConfirmRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureCustomerImporterAuthorized();
        if (request.Rows is null || request.Rows.Count == 0)
        {
            return new CsvImportCommitResultDto(false, PolicyName, 0, ["At least one row is required to confirm import."]);
        }

        if (request.Rows.Count > MaxRowCount)
        {
            return new CsvImportCommitResultDto(false, PolicyName, 0, [$"Import cannot exceed {MaxRowCount} rows."]);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var preview = await ValidateCustomerRowsAsync(request.Rows, cancellationToken);
        if (!preview.IsValid)
        {
            var errors = preview.FileErrors
                .Concat(preview.Rows.Where(r => !r.IsValid).Select(r => $"Row {r.RowNumber}: {string.Join(" ", r.Errors)}"))
                .ToList();
            return new CsvImportCommitResultDto(false, PolicyName, 0, errors);
        }

        var now = timeProvider.GetUtcNow();
        var notificationTypes = Enum.GetValues<NotificationType>();
        var createdUsers = new List<User>(preview.Rows.Count);
        foreach (var row in preview.Rows)
        {
            var tempPassword = PasswordGenerator.GenerateTemporaryPassword();
            var user = new User
            {
                Role = Role.EndUser,
                ZoneId = row.ResolvedZoneId,
                Name = row.Name,
                Email = row.Email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(tempPassword),
                Phone = row.Phone,
                IsActive = true,
                EmailNotificationsEnabled = true,
                SmsNotificationsEnabled = false,
                CreatedAt = now
            };
            createdUsers.Add(user);
            dbContext.DomainUsers.Add(user);
            if (userManager is not null && roleManager is not null && await roleManager.RoleExistsAsync("EndUser"))
            {
                var identityUser = new ApplicationUser
                {
                    Id = user.Id,
                    UserName = user.Email,
                    Email = user.Email,
                    PhoneNumber = user.Phone,
                    FullName = user.Name,
                    ZoneId = user.ZoneId,
                    CustomerId = user.Id,
                    IsActive = true,
                    CreatedAtUtc = now,
                    LockoutEnabled = true
                };
                var createIdentityResult = await userManager.CreateAsync(identityUser, tempPassword);
                if (!createIdentityResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    var identityErrors = createIdentityResult.Errors.Select(error => error.Description).ToList();
                    return new CsvImportCommitResultDto(false, PolicyName, 0, identityErrors);
                }

                var roleResult = await userManager.AddToRoleAsync(identityUser, "EndUser");
                if (!roleResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    var roleErrors = roleResult.Errors.Select(error => error.Description).ToList();
                    return new CsvImportCommitResultDto(false, PolicyName, 0, roleErrors);
                }
            }
            foreach (var type in notificationTypes)
            {
                dbContext.UserNotificationPreferences.Add(new UserNotificationPreference
                {
                    UserId = user.Id,
                    Type = type,
                    IsEnabled = true
                });
            }
        }

        if (currentUser.UserId is Guid actorId)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "Imported",
                Resource = $"Customers:CSV ({createdUsers.Count})",
                Status = AuditLogStatus.Success,
                Timestamp = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new CsvImportCommitResultDto(true, PolicyName, createdUsers.Count, []);
    }

    public async Task<MeterImportPreviewDto> PreviewMetersAsync(
        string fileName,
        long fileSizeBytes,
        Stream csvStream,
        CancellationToken cancellationToken = default)
    {
        EnsureImporterAuthorized();
        var fileErrors = ValidateFileMetadata(fileName, fileSizeBytes);
        if (fileErrors.Count > 0)
        {
            return new MeterImportPreviewDto(false, PolicyName, 0, 0, 0, fileErrors, []);
        }

        var parsed = await ParseCsvAsync(csvStream, cancellationToken);
        if (parsed.Errors.Count > 0)
        {
            return new MeterImportPreviewDto(false, PolicyName, 0, 0, 0, parsed.Errors, []);
        }

        var headers = MapHeaders(parsed.Headers);
        if (!headers.ContainsKey("meternumber") || !headers.ContainsKey("customeremail"))
        {
            return new MeterImportPreviewDto(
                false,
                PolicyName,
                0,
                0,
                0,
                ["CSV must include required columns: MeterNumber, CustomerEmail."],
                []);
        }

        var inputs = parsed.Rows.Select(row => new MeterImportRowInput(
            row.RowNumber,
            GetCell(row.Values, headers, "meternumber"),
            GetCell(row.Values, headers, "customeremail"),
            headers.TryGetValue("tariffcategory", out var tariffIndex) ? GetCellAt(row.Values, tariffIndex) : null,
            headers.TryGetValue("status", out var statusIndex) ? GetCellAt(row.Values, statusIndex) : null,
            headers.TryGetValue("initialreading", out var readingIndex) ? GetCellAt(row.Values, readingIndex) :
                headers.TryGetValue("lastreading", out var lastReadingIndex) ? GetCellAt(row.Values, lastReadingIndex) : null,
            headers.TryGetValue("installeddate", out var installedIndex) ? GetCellAt(row.Values, installedIndex) : null,
            headers.TryGetValue("zonename", out var zoneIndex) ? GetCellAt(row.Values, zoneIndex) : null)).ToList();

        return await ValidateMeterRowsAsync(inputs, cancellationToken);
    }

    public async Task<CsvImportCommitResultDto> ConfirmMetersAsync(
        MeterImportConfirmRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureImporterAuthorized();
        if (request.Rows is null || request.Rows.Count == 0)
        {
            return new CsvImportCommitResultDto(false, PolicyName, 0, ["At least one row is required to confirm import."]);
        }

        if (request.Rows.Count > MaxRowCount)
        {
            return new CsvImportCommitResultDto(false, PolicyName, 0, [$"Import cannot exceed {MaxRowCount} rows."]);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var preview = await ValidateMeterRowsAsync(request.Rows, cancellationToken);
        if (!preview.IsValid)
        {
            var errors = preview.FileErrors
                .Concat(preview.Rows.Where(r => !r.IsValid).Select(r => $"Row {r.RowNumber}: {string.Join(" ", r.Errors)}"))
                .ToList();
            return new CsvImportCommitResultDto(false, PolicyName, 0, errors);
        }

        var now = timeProvider.GetUtcNow();
        foreach (var row in preview.Rows)
        {
            dbContext.Meters.Add(new Meter
            {
                MeterNumber = row.MeterNumber,
                OwnerUserId = row.ResolvedOwnerId!.Value,
                ZoneId = row.ResolvedZoneId!.Value,
                Status = row.Status!.Value,
                LastReading = row.InitialReading!.Value,
                InstalledDate = row.InstalledDate!.Value,
                TariffCategory = row.TariffCategory!.Value
            });
        }

        if (currentUser.UserId is Guid actorId)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "Imported",
                Resource = $"Meters:CSV ({preview.Rows.Count})",
                Status = AuditLogStatus.Success,
                Timestamp = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new CsvImportCommitResultDto(true, PolicyName, preview.Rows.Count, []);
    }

    private async Task<CustomerImportPreviewDto> ValidateCustomerRowsAsync(
        IReadOnlyList<CustomerImportRowInput> inputs,
        CancellationToken cancellationToken)
    {
        var zones = await dbContext.Zones.AsNoTracking()
            .Select(zone => new { zone.Id, zone.Name, zone.Status })
            .ToListAsync(cancellationToken);
        var zonesById = zones.ToDictionary(z => z.Id);
        var zonesByName = zones.ToDictionary(z => z.Name.Trim().ToLowerInvariant(), z => z);

        var normalizedEmails = inputs
            .Select(r => User.NormalizeEmail(r.Email ?? string.Empty))
            .Where(e => !string.IsNullOrEmpty(e))
            .Distinct()
            .ToArray();
        var existingEmails = (await dbContext.DomainUsers.AsNoTracking()
            .Where(user => normalizedEmails.Contains(user.Email))
            .Select(user => user.Email)
            .ToListAsync(cancellationToken))
            .Concat(await dbContext.Users.AsNoTracking()
                .Where(user => user.Email != null && normalizedEmails.Contains(user.Email))
                .Select(user => user.Email!)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var previews = new List<CustomerImportRowPreview>(inputs.Count);

        foreach (var input in inputs)
        {
            var errors = new List<string>();
            var name = (input.Name ?? string.Empty).Trim();
            var email = User.NormalizeEmail(input.Email ?? string.Empty);
            var phone = (input.Phone ?? string.Empty).Trim();
            var zoneName = input.ZoneName?.Trim();

            if (string.IsNullOrEmpty(name) || name.Length > 200)
                errors.Add("Name is required and must be 1-200 characters.");

            if (string.IsNullOrEmpty(email) || email.Length > 320 || !IsValidEmail(email))
                errors.Add("A valid email address is required.");
            else
            {
                if (!seenEmails.Add(email))
                    errors.Add("Duplicate email address within CSV.");
                if (existingEmails.Contains(email))
                    errors.Add("An account with this email already exists.");
            }

            if (string.IsNullOrEmpty(phone) || phone.Length > 32 || !PhoneRegex().IsMatch(phone))
                errors.Add("A valid phone number (7-20 digits) is required.");

            Guid? resolvedZoneId = null;
            string? resolvedZoneName = null;
            if (currentUser.Role == Role.ZoneAdmin)
            {
                if (!currentUser.ZoneId.HasValue || !zonesById.TryGetValue(currentUser.ZoneId.Value, out var adminZone))
                {
                    errors.Add("Your account is not assigned to a valid zone.");
                }
                else if (adminZone.Status != ZoneStatus.Active)
                {
                    errors.Add("Your assigned zone is not active.");
                }
                else if (!string.IsNullOrEmpty(zoneName) &&
                         !string.Equals(zoneName, adminZone.Name, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add($"Zone admins can only import customers into their assigned zone ({adminZone.Name}).");
                }
                else
                {
                    resolvedZoneId = adminZone.Id;
                    resolvedZoneName = adminZone.Name;
                }
            }
            else
            {
                if (string.IsNullOrEmpty(zoneName))
                {
                    errors.Add("ZoneName is required.");
                }
                else if (!zonesByName.TryGetValue(zoneName.ToLowerInvariant(), out var targetZone))
                {
                    errors.Add($"Zone '{zoneName}' does not exist.");
                }
                else if (targetZone.Status != ZoneStatus.Active)
                {
                    errors.Add($"Zone '{targetZone.Name}' is not active.");
                }
                else
                {
                    resolvedZoneId = targetZone.Id;
                    resolvedZoneName = targetZone.Name;
                }
            }

            previews.Add(new CustomerImportRowPreview(
                input.RowNumber,
                name,
                email,
                phone,
                resolvedZoneId,
                resolvedZoneName,
                errors));
        }

        var validCount = previews.Count(r => r.IsValid);
        var errorCount = previews.Count - validCount;
        return new CustomerImportPreviewDto(
            errorCount == 0 && previews.Count > 0,
            PolicyName,
            previews.Count,
            validCount,
            errorCount,
            [],
            previews);
    }

    private async Task<MeterImportPreviewDto> ValidateMeterRowsAsync(
        IReadOnlyList<MeterImportRowInput> inputs,
        CancellationToken cancellationToken)
    {
        var meterNumbers = inputs
            .Select(r => (r.MeterNumber ?? string.Empty).Trim())
            .Where(m => !string.IsNullOrEmpty(m))
            .ToArray();
        var lowerMeterNumbers = meterNumbers.Select(m => m.ToLowerInvariant()).Distinct().ToArray();
        var existingMeters = (await dbContext.Meters.AsNoTracking()
            .Where(m => lowerMeterNumbers.Contains(m.MeterNumber.ToLower()))
            .Select(m => m.MeterNumber)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var customerEmails = inputs
            .Select(r => User.NormalizeEmail(r.CustomerEmail ?? string.Empty))
            .Where(e => !string.IsNullOrEmpty(e))
            .Distinct()
            .ToArray();
        var customersByEmail = await dbContext.DomainUsers.AsNoTracking()
            .Where(u => customerEmails.Contains(u.Email))
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.Role,
                u.IsActive,
                u.ZoneId,
                ZoneName = u.Zone != null ? u.Zone.Name : null,
                ZoneStatus = u.Zone != null ? (ZoneStatus?)u.Zone.Status : null
            })
            .ToDictionaryAsync(u => u.Email, StringComparer.OrdinalIgnoreCase, cancellationToken);

        var customerIds = customersByEmail.Values.Select(c => c.Id).Distinct().ToArray();
        var existingMeterCounts = await dbContext.Meters.AsNoTracking()
            .Where(m => customerIds.Contains(m.OwnerUserId))
            .GroupBy(m => m.OwnerUserId)
            .Select(g => new { OwnerUserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.OwnerUserId, x => x.Count, cancellationToken);
        var queuedMeterCounts = new Dictionary<Guid, int>();

        var seenMeterNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var previews = new List<MeterImportRowPreview>(inputs.Count);
        var now = timeProvider.GetUtcNow();

        foreach (var input in inputs)
        {
            var errors = new List<string>();
            var meterNumber = (input.MeterNumber ?? string.Empty).Trim();
            var customerEmail = User.NormalizeEmail(input.CustomerEmail ?? string.Empty);
            var zoneName = input.ZoneName?.Trim();

            if (string.IsNullOrEmpty(meterNumber) || meterNumber.Length < 4 || meterNumber.Length > 100)
                errors.Add("MeterNumber is required and must be 4-100 characters.");
            else
            {
                if (!seenMeterNumbers.Add(meterNumber))
                    errors.Add("Duplicate MeterNumber within CSV.");
                if (existingMeters.Contains(meterNumber))
                    errors.Add($"Meter '{meterNumber}' already exists.");
            }

            Guid? resolvedOwnerId = null;
            Guid? resolvedZoneId = null;
            string? resolvedZoneName = null;

            if (string.IsNullOrEmpty(customerEmail) || !IsValidEmail(customerEmail))
            {
                errors.Add("A valid CustomerEmail is required.");
            }
            else if (!customersByEmail.TryGetValue(customerEmail, out var customer))
            {
                errors.Add($"Customer '{customerEmail}' does not exist.");
            }
            else if (customer.Role != Role.EndUser)
            {
                errors.Add($"User '{customerEmail}' is not an EndUser customer.");
            }
            else if (!customer.IsActive)
            {
                errors.Add($"Customer '{customerEmail}' is deactivated.");
            }
            else if (!customer.ZoneId.HasValue || string.IsNullOrEmpty(customer.ZoneName))
            {
                errors.Add($"Customer '{customerEmail}' is not assigned to a zone.");
            }
            else if (customer.ZoneStatus != ZoneStatus.Active)
            {
                errors.Add($"Customer's zone '{customer.ZoneName}' is not active.");
            }
            else if (currentUser.Role == Role.ZoneAdmin && customer.ZoneId != currentUser.ZoneId)
            {
                errors.Add($"Zone admins can only import meters for customers in their assigned zone.");
            }
            else if (!string.IsNullOrEmpty(zoneName) &&
                     !string.Equals(zoneName, customer.ZoneName, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"ZoneName '{zoneName}' does not match customer's assigned zone '{customer.ZoneName}'.");
            }
            else
            {
                var existingCount = existingMeterCounts.GetValueOrDefault(customer.Id, 0);
                var batchCount = queuedMeterCounts.GetValueOrDefault(customer.Id, 0);
                if (existingCount + batchCount >= 2)
                {
                    errors.Add($"Customer '{customerEmail}' already has the maximum of 2 meters assigned.");
                }
                else
                {
                    queuedMeterCounts[customer.Id] = batchCount + 1;
                    resolvedOwnerId = customer.Id;
                    resolvedZoneId = customer.ZoneId;
                    resolvedZoneName = customer.ZoneName;
                }
            }

            var tariff = TariffCategory.Residential;
            if (!string.IsNullOrWhiteSpace(input.TariffCategory))
            {
                if (!Enum.TryParse<TariffCategory>(input.TariffCategory.Trim(), ignoreCase: true, out tariff) ||
                    !Enum.IsDefined(tariff))
                {
                    errors.Add("TariffCategory must be Residential, Commercial, Industrial, or Agricultural.");
                }
            }

            var status = MeterStatus.Active;
            if (!string.IsNullOrWhiteSpace(input.Status))
            {
                if (!Enum.TryParse<MeterStatus>(input.Status.Trim(), ignoreCase: true, out status) ||
                    !Enum.IsDefined(status))
                {
                    errors.Add("Status must be Active, Inactive, Faulty, or Retired.");
                }
            }

            var initialReading = 0m;
            if (!string.IsNullOrWhiteSpace(input.InitialReading))
            {
                if (!decimal.TryParse(input.InitialReading.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out initialReading) ||
                    initialReading < 0m)
                {
                    errors.Add("InitialReading must be a non-negative number.");
                }
            }

            var installedDate = now;
            if (!string.IsNullOrWhiteSpace(input.InstalledDate))
            {
                if (!DateTimeOffset.TryParse(
                        input.InstalledDate.Trim(),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                        out installedDate))
                {
                    errors.Add("InstalledDate must be a valid date.");
                }
            }

            previews.Add(new MeterImportRowPreview(
                input.RowNumber,
                meterNumber,
                customerEmail,
                tariff,
                status,
                initialReading,
                installedDate.ToUniversalTime(),
                resolvedOwnerId,
                resolvedZoneId,
                resolvedZoneName,
                errors));
        }

        var validCount = previews.Count(r => r.IsValid);
        var errorCount = previews.Count - validCount;
        return new MeterImportPreviewDto(
            errorCount == 0 && previews.Count > 0,
            PolicyName,
            previews.Count,
            validCount,
            errorCount,
            [],
            previews);
    }

    private void EnsureCustomerImporterAuthorized()
    {
        if (currentUser.Role != Role.ZoneAdmin)
        {
            throw new InvalidPagedQueryException("role", "Only ZoneAdmin users can create or import customers within their assigned zone.");
        }
    }

    private void EnsureImporterAuthorized()
    {
        if (currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise))
        {
            throw new InvalidPagedQueryException("role", "Only ZoneAdmin or Enterprise users can perform CSV imports.");
        }
    }

    private static List<string> ValidateFileMetadata(string fileName, long fileSizeBytes)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(fileName) || !fileName.Trim().EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Only .csv files are supported.");
        }

        if (fileSizeBytes <= 0)
        {
            errors.Add("The uploaded CSV file is empty.");
        }
        else if (fileSizeBytes > MaxFileSizeBytes)
        {
            errors.Add($"CSV file size cannot exceed {MaxFileSizeBytes / (1024 * 1024)} MB.");
        }

        return errors;
    }

    private static async Task<(IReadOnlyList<string> Headers, IReadOnlyList<(int RowNumber, IReadOnlyList<string> Values)> Rows, IReadOnlyList<string> Errors)> ParseCsvAsync(
        Stream csvStream,
        CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(csvStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var content = await reader.ReadToEndAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(content))
        {
            return ([], [], ["The CSV file contains no data."]);
        }

        var records = ParseCsvRecords(content);
        if (records.Count == 0)
        {
            return ([], [], ["The CSV file contains no header row."]);
        }

        var headerRow = records[0].Select(h => h.Trim()).ToList();
        if (headerRow.Count == 0 || headerRow.All(string.IsNullOrWhiteSpace))
        {
            return ([], [], ["The CSV header row is empty."]);
        }

        var rows = new List<(int RowNumber, IReadOnlyList<string> Values)>();
        var errors = new List<string>();
        for (var i = 1; i < records.Count; i++)
        {
            var record = records[i];
            if (record.Count == 1 && string.IsNullOrWhiteSpace(record[0]))
            {
                continue;
            }

            if (record.Count != headerRow.Count)
            {
                errors.Add($"Row {i + 1} has {record.Count} column(s), expected {headerRow.Count}.");
                continue;
            }

            rows.Add((i + 1, record));
            if (rows.Count > MaxRowCount)
            {
                errors.Add($"CSV cannot contain more than {MaxRowCount} data rows.");
                break;
            }
        }

        if (rows.Count == 0 && errors.Count == 0)
        {
            errors.Add("The CSV file contains no data rows.");
        }

        return (headerRow, rows, errors);
    }

    private static List<List<string>> ParseCsvRecords(string content)
    {
        var records = new List<List<string>>();
        var currentRecord = new List<string>();
        var currentField = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        currentField.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentField.Append(ch);
                }
            }
            else
            {
                if (ch == '"')
                {
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    currentRecord.Add(currentField.ToString());
                    currentField.Clear();
                }
                else if (ch == '\r' || ch == '\n')
                {
                    if (ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                    {
                        i++;
                    }

                    currentRecord.Add(currentField.ToString());
                    currentField.Clear();
                    records.Add(currentRecord);
                    currentRecord = [];
                }
                else
                {
                    currentField.Append(ch);
                }
            }
        }

        if (currentField.Length > 0 || currentRecord.Count > 0)
        {
            currentRecord.Add(currentField.ToString());
            records.Add(currentRecord);
        }

        return records;
    }

    private static Dictionary<string, int> MapHeaders(IReadOnlyList<string> headers)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headers.Count; i++)
        {
            var key = headers[i].Trim().Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
            if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key))
            {
                map[key] = i;
            }
        }

        return map;
    }

    private static string GetCell(IReadOnlyList<string> values, IReadOnlyDictionary<string, int> headers, string key) =>
        headers.TryGetValue(key, out var index) ? GetCellAt(values, index) : string.Empty;

    private static string GetCellAt(IReadOnlyList<string> values, int index) =>
        index >= 0 && index < values.Count ? values[index].Trim() : string.Empty;

    private static bool IsValidEmail(string email)
    {
        try
        {
            var addr = new MailAddress(email);
            return string.Equals(addr.Address, email, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
