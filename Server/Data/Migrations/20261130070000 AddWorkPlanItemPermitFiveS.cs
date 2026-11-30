using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Data.Migrations
{
    /// <summary>
    /// 30/11/2026: dòng kế hoạch thêm (15) GPLV, (16) 5S dự kiến; dòng báo cáo lưu giá trị GPLV / 5S đã chép từ kế hoạch
    /// (PlanWorkPermit / PlanFiveS) để biết ô báo cáo còn theo kế hoạch hay kỹ sư đã sửa. Chỉ thêm cột null, không đụng dữ liệu.
    /// </summary>
    public partial class AddWorkPlanItemPermitFiveS : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FiveS",
                schema: "dbo",
                table: "WorkPlanItem",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkPermit",
                schema: "dbo",
                table: "WorkPlanItem",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanFiveS",
                schema: "dbo",
                table: "WorkReportItem",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanWorkPermit",
                schema: "dbo",
                table: "WorkReportItem",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FiveS",
                schema: "dbo",
                table: "WorkPlanItem");

            migrationBuilder.DropColumn(
                name: "WorkPermit",
                schema: "dbo",
                table: "WorkPlanItem");

            migrationBuilder.DropColumn(
                name: "PlanFiveS",
                schema: "dbo",
                table: "WorkReportItem");

            migrationBuilder.DropColumn(
                name: "PlanWorkPermit",
                schema: "dbo",
                table: "WorkReportItem");
        }
    }
}