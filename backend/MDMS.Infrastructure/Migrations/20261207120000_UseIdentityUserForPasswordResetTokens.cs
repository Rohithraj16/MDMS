using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MDMS.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261207120000_UseIdentityUserForPasswordResetTokens")]
public sealed class UseIdentityUserForPasswordResetTokens : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM \"PasswordResetTokens\"");
        migrationBuilder.DropForeignKey(
            name: "FK_PasswordResetTokens_Users_UserId",
            table: "PasswordResetTokens");
        migrationBuilder.AddForeignKey(
            name: "FK_PasswordResetTokens_AspNetUsers_UserId",
            table: "PasswordResetTokens",
            column: "UserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_PasswordResetTokens_AspNetUsers_UserId",
            table: "PasswordResetTokens");
        migrationBuilder.AddForeignKey(
            name: "FK_PasswordResetTokens_Users_UserId",
            table: "PasswordResetTokens",
            column: "UserId",
            principalTable: "Users",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
