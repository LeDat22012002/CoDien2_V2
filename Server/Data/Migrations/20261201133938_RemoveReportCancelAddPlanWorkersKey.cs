using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveReportCancelAddPlanWorkersKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Bỏ chức năng hủy (01/12/2026): dòng đã hủy → dòng thường, lý do chuyển vào (17) Diễn giải
            // ("Không thực hiện: …", nối sau diễn giải đã có), xóa giờ thực tế (việc không làm = (12) trống, không tính giờ)
            migrationBuilder.Sql("""
                UPDATE dbo.WorkReportItem
                SET Explanation = LEFT(
                        CASE
                            WHEN Explanation IS NULL OR LTRIM(RTRIM(Explanation)) = N''
                                THEN N'Không thực hiện: ' + ISNULL(CancelReason, N'')
                            ELSE Explanation + NCHAR(10) + N'Không thực hiện: ' + ISNULL(CancelReason, N'')
                        END, 1000),
                    ActualMinutes = NULL
                WHERE IsCancelled = 1;
                """);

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

            migrationBuilder.AddColumn<string>(
                name: "PlanWorkersKey",
                schema: "dbo",
                table: "WorkReportItem",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PlanWorkersKey",
                schema: "dbo",
                table: "WorkReportItem");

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

            // Không khôi phục được dòng đã hủy (lý do đã nằm trong Diễn giải)
        }
    }
}
