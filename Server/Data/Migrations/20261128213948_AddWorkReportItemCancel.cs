using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkReportItemCancel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                schema: "dbo",
                table: "WorkReportItem",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                schema: "dbo",
                table: "WorkReportItem",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelledBy",
                schema: "dbo",
                table: "WorkReportItem",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCancelled",
                schema: "dbo",
                table: "WorkReportItem",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancelReason",
                schema: "dbo",
                table: "WorkReportItem");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                schema: "dbo",
                table: "WorkReportItem");

            migrationBuilder.DropColumn(
                name: "CancelledBy",
                schema: "dbo",
                table: "WorkReportItem");

            migrationBuilder.DropColumn(
                name: "IsCancelled",
                schema: "dbo",
                table: "WorkReportItem");
        }
    }
}
