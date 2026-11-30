using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Data.Migrations
{
    /// <summary>
    /// 30/11/2026: (8) Số người nhập tay khi chưa ghi tên người thực hiện ở (9) (kế hoạch chưa biết ai làm).
    /// Thêm cột int null vào WorkPlanItem và WorkReportItem (dòng báo cáo chép từ kế hoạch). Không đụng dữ liệu cũ.
    /// </summary>
    public partial class AddWorkItemManualWorkerCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ManualWorkerCount",
                schema: "dbo",
                table: "WorkPlanItem",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ManualWorkerCount",
                schema: "dbo",
                table: "WorkReportItem",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ManualWorkerCount",
                schema: "dbo",
                table: "WorkPlanItem");

            migrationBuilder.DropColumn(
                name: "ManualWorkerCount",
                schema: "dbo",
                table: "WorkReportItem");
        }
    }
}