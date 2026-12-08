using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MDMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MoveUserForeignKeysToIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM "Users" legacy
                        WHERE length(legacy."Email") > 256
                           OR legacy."Role" NOT IN ('EndUser', 'ZoneAdmin', 'Enterprise')) THEN
                        RAISE EXCEPTION 'Cannot migrate user foreign keys: legacy email length or role is not supported by Identity.';
                    END IF;

                    IF EXISTS (
                        SELECT UPPER(legacy."Email")
                        FROM "Users" legacy
                        GROUP BY UPPER(legacy."Email")
                        HAVING COUNT(*) > 1) THEN
                        RAISE EXCEPTION 'Cannot migrate user foreign keys: legacy users contain case-insensitive duplicate emails.';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM "Users" legacy
                        JOIN "AspNetUsers" identity_user ON identity_user."Id" = legacy."Id"
                        WHERE identity_user."NormalizedEmail" IS DISTINCT FROM UPPER(legacy."Email")) THEN
                        RAISE EXCEPTION 'Cannot migrate user foreign keys: a legacy user ID has a different Identity email.';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM "Users" legacy
                        JOIN "AspNetUsers" identity_user
                          ON identity_user."NormalizedEmail" = UPPER(legacy."Email")
                         AND identity_user."Id" <> legacy."Id") THEN
                        RAISE EXCEPTION 'Cannot migrate user foreign keys: a legacy user email belongs to a different Identity account.';
                    END IF;
                END $$;

                INSERT INTO "AspNetUsers" (
                    "Id", "FullName", "ZoneId", "CustomerId", "IsActive", "CreatedAtUtc", "DeactivatedAtUtc",
                    "UserName", "NormalizedUserName", "Email", "NormalizedEmail", "EmailConfirmed", "PasswordHash",
                    "SecurityStamp", "ConcurrencyStamp", "PhoneNumber", "PhoneNumberConfirmed", "TwoFactorEnabled",
                    "LockoutEnd", "LockoutEnabled", "AccessFailedCount")
                SELECT legacy."Id", legacy."Name", legacy."ZoneId", NULL, legacy."IsActive", legacy."CreatedAt",
                    legacy."DeactivatedAt", legacy."Email", UPPER(legacy."Email"), legacy."Email", UPPER(legacy."Email"),
                    FALSE, NULL, gen_random_uuid()::text, gen_random_uuid()::text, NULLIF(legacy."Phone", ''), FALSE, FALSE,
                    NULL, TRUE, 0
                FROM "Users" legacy
                WHERE NOT EXISTS (
                    SELECT 1 FROM "AspNetUsers" identity_user WHERE identity_user."Id" = legacy."Id");

                INSERT INTO "AspNetUserRoles" ("UserId", "RoleId")
                SELECT legacy."Id", identity_role."Id"
                FROM "Users" legacy
                JOIN "AspNetRoles" identity_role
                  ON identity_role."Name" = CASE legacy."Role"
                      WHEN 'Enterprise' THEN 'EnterpriseAdmin'
                      ELSE legacy."Role"
                  END
                ON CONFLICT ("UserId", "RoleId") DO NOTHING;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_AuditLogs_Users_UserId",
                table: "AuditLogs");

            migrationBuilder.DropForeignKey(
                name: "FK_Bills_Users_CustomerId",
                table: "Bills");

            migrationBuilder.DropForeignKey(
                name: "FK_Meters_Users_OwnerUserId",
                table: "Meters");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_Users_UserId",
                table: "Notifications");

            migrationBuilder.DropForeignKey(
                name: "FK_UserNotificationPreferences_Users_UserId",
                table: "UserNotificationPreferences");

            migrationBuilder.DropForeignKey(
                name: "FK_Zones_Users_AdminUserId",
                table: "Zones");

            migrationBuilder.AddForeignKey(
                name: "FK_AuditLogs_AspNetUsers_UserId",
                table: "AuditLogs",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Bills_AspNetUsers_CustomerId",
                table: "Bills",
                column: "CustomerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Meters_AspNetUsers_OwnerUserId",
                table: "Meters",
                column: "OwnerUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_AspNetUsers_UserId",
                table: "Notifications",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UserNotificationPreferences_AspNetUsers_UserId",
                table: "UserNotificationPreferences",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Zones_AspNetUsers_AdminUserId",
                table: "Zones",
                column: "AdminUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                WITH referenced_users AS (
                    SELECT "UserId" AS "Id" FROM "AuditLogs"
                    UNION SELECT "CustomerId" FROM "Bills"
                    UNION SELECT "OwnerUserId" FROM "Meters"
                    UNION SELECT "UserId" FROM "Notifications"
                    UNION SELECT "UserId" FROM "UserNotificationPreferences"
                    UNION SELECT "AdminUserId" FROM "Zones" WHERE "AdminUserId" IS NOT NULL
                )
                INSERT INTO "Users" (
                    "Id", "Role", "ZoneId", "Name", "Email", "PasswordHash", "Phone", "IsActive", "CreatedAt", "DeactivatedAt")
                SELECT identity_user."Id",
                    CASE COALESCE(identity_role."Name", 'EndUser')
                        WHEN 'EnterpriseAdmin' THEN 'Enterprise'
                        ELSE COALESCE(identity_role."Name", 'EndUser')
                    END,
                    identity_user."ZoneId", identity_user."FullName", identity_user."Email",
                    COALESCE(identity_user."PasswordHash", 'identity-account-no-legacy-password'),
                    LEFT(COALESCE(identity_user."PhoneNumber", ''), 32), identity_user."IsActive",
                    identity_user."CreatedAtUtc", identity_user."DeactivatedAtUtc"
                FROM referenced_users referenced
                JOIN "AspNetUsers" identity_user ON identity_user."Id" = referenced."Id"
                LEFT JOIN LATERAL (
                    SELECT role."Name"
                    FROM "AspNetUserRoles" user_role
                    JOIN "AspNetRoles" role ON role."Id" = user_role."RoleId"
                    WHERE user_role."UserId" = identity_user."Id"
                    ORDER BY role."Name"
                    LIMIT 1
                ) identity_role ON TRUE
                WHERE NOT EXISTS (SELECT 1 FROM "Users" legacy WHERE legacy."Id" = identity_user."Id");
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_AuditLogs_AspNetUsers_UserId",
                table: "AuditLogs");

            migrationBuilder.DropForeignKey(
                name: "FK_Bills_AspNetUsers_CustomerId",
                table: "Bills");

            migrationBuilder.DropForeignKey(
                name: "FK_Meters_AspNetUsers_OwnerUserId",
                table: "Meters");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_AspNetUsers_UserId",
                table: "Notifications");

            migrationBuilder.DropForeignKey(
                name: "FK_UserNotificationPreferences_AspNetUsers_UserId",
                table: "UserNotificationPreferences");

            migrationBuilder.DropForeignKey(
                name: "FK_Zones_AspNetUsers_AdminUserId",
                table: "Zones");

            migrationBuilder.AddForeignKey(
                name: "FK_AuditLogs_Users_UserId",
                table: "AuditLogs",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Bills_Users_CustomerId",
                table: "Bills",
                column: "CustomerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Meters_Users_OwnerUserId",
                table: "Meters",
                column: "OwnerUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_Users_UserId",
                table: "Notifications",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UserNotificationPreferences_Users_UserId",
                table: "UserNotificationPreferences",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Zones_Users_AdminUserId",
                table: "Zones",
                column: "AdminUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
