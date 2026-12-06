using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MDMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddManasaPhase2Fields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "Zones",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "Zones",
                type: "double precision",
                nullable: true);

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

            migrationBuilder.Sql(
                """
                UPDATE "Zones"
                SET "Latitude" = CASE "Name"
                        WHEN 'Mangalore' THEN 12.9141
                        WHEN 'Udupi' THEN 13.3409
                        WHEN 'Surathkal' THEN 13.0108
                        WHEN 'Mulki' THEN 13.0914
                    END,
                    "Longitude" = CASE "Name"
                        WHEN 'Mangalore' THEN 74.8560
                        WHEN 'Udupi' THEN 74.7421
                        WHEN 'Surathkal' THEN 74.7943
                        WHEN 'Mulki' THEN 74.7946
                    END
                WHERE "Latitude" IS NULL
                  AND "Longitude" IS NULL
                  AND "Name" IN ('Mangalore', 'Udupi', 'Surathkal', 'Mulki');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "Zones");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "Zones");

            migrationBuilder.DropColumn(
                name: "EmailNotificationsEnabled",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SmsNotificationsEnabled",
                table: "Users");
        }
    }
}
