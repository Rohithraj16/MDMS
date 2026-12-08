using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MDMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MoveNotificationFlagsToIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EmailNotificationsEnabled",
                table: "AspNetUsers",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "SmsNotificationsEnabled",
                table: "AspNetUsers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                UPDATE "AspNetUsers" identity_user
                SET "EmailNotificationsEnabled" = legacy."EmailNotificationsEnabled",
                    "SmsNotificationsEnabled" = legacy."SmsNotificationsEnabled"
                FROM "Users" legacy
                WHERE legacy."Id" = identity_user."Id";
                """);

            migrationBuilder.DropColumn(name: "EmailNotificationsEnabled", table: "Users");
            migrationBuilder.DropColumn(name: "SmsNotificationsEnabled", table: "Users");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmailNotificationsEnabled",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "SmsNotificationsEnabled",
                table: "AspNetUsers");

            migrationBuilder.AddColumn<bool>(
                name: "EmailNotificationsEnabled",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "SmsNotificationsEnabled",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                UPDATE "Users" legacy
                SET "EmailNotificationsEnabled" = identity_user."EmailNotificationsEnabled",
                    "SmsNotificationsEnabled" = identity_user."SmsNotificationsEnabled"
                FROM "AspNetUsers" identity_user
                WHERE legacy."Id" = identity_user."Id";
                """);
        }
    }
}
