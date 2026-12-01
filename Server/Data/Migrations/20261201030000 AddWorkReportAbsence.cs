using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Data.Migrations
{
    /// <summary>
    /// 01/12/2026: tab "Nhân sự tổ" của báo cáo — bảng WorkReportAbsence (người vắng cả ngày, mỗi người mỗi ngày 1 dòng)
    /// và WeeklyForm.MemberCount (quân số tổ/kíp chụp vào form). Không đụng dữ liệu cũ.
    /// </summary>
    public partial class AddWorkReportAbsence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MemberCount",
                schema: "dbo",
                table: "WeeklyForm",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WorkReportAbsence",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WorkReportUnitId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    AbsenceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkReportAbsence", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkReportAbsence_WorkReportUnit_WorkReportUnitId",
                        column: x => x.WorkReportUnitId,
                        principalSchema: "dbo",
                        principalTable: "WorkReportUnit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkReportAbsence_EmployeeId_AbsenceDate",
                schema: "dbo",
                table: "WorkReportAbsence",
                columns: new[] { "EmployeeId", "AbsenceDate" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_WorkReportAbsence_WorkReportUnitId_AbsenceDate",
                schema: "dbo",
                table: "WorkReportAbsence",
                columns: new[] { "WorkReportUnitId", "AbsenceDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorkReportAbsence",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "MemberCount",
                schema: "dbo",
                table: "WeeklyForm");
        }
    }
}