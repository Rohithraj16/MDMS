using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MDMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase3AlertEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActiveRuleKey",
                table: "Alerts",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Details",
                table: "Alerts",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastChangedAt",
                table: "Alerts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LastChangedByUserId",
                table: "Alerts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "Alerts",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_ActiveRuleKey",
                table: "Alerts",
                column: "ActiveRuleKey",
                unique: true,
                filter: "\"ActiveRuleKey\" IS NOT NULL AND \"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_LastChangedByUserId",
                table: "Alerts",
                column: "LastChangedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Alerts_Users_LastChangedByUserId",
                table: "Alerts",
                column: "LastChangedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Alerts_Users_LastChangedByUserId",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_ActiveRuleKey",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_LastChangedByUserId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ActiveRuleKey",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Details",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "LastChangedAt",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "LastChangedByUserId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "Alerts");
        }
    }
}
