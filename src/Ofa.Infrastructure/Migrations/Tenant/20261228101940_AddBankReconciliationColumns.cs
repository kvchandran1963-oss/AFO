using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ofa.Infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class AddBankReconciliationColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "BankClearedDate",
                table: "LedgerEntries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankStatementRef",
                table: "LedgerEntries",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_LedgerId_PostingDate_BankClearedDate",
                table: "LedgerEntries",
                columns: new[] { "LedgerId", "PostingDate", "BankClearedDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LedgerEntries_LedgerId_PostingDate_BankClearedDate",
                table: "LedgerEntries");

            migrationBuilder.DropColumn(
                name: "BankClearedDate",
                table: "LedgerEntries");

            migrationBuilder.DropColumn(
                name: "BankStatementRef",
                table: "LedgerEntries");
        }
    }
}
