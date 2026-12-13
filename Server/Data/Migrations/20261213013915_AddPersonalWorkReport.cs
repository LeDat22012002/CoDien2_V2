using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPersonalWorkReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PersonalWorkshopIds",
                schema: "dbo",
                table: "WorkReportSetting",
                type: "varchar(max)",
                unicode: false,
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "DayMode",
                schema: "dbo",
                table: "WorkReportItem",
                type: "varchar(10)",
                unicode: false,
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MinutesPerDay",
                schema: "dbo",
                table: "WorkReportItem",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkDates",
                schema: "dbo",
                table: "WorkReportItem",
                type: "varchar(max)",
                unicode: false,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DayMode",
                schema: "dbo",
                table: "WorkPlanItem",
                type: "varchar(10)",
                unicode: false,
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MinutesPerDay",
                schema: "dbo",
                table: "WorkPlanItem",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkDates",
                schema: "dbo",
                table: "WorkPlanItem",
                type: "varchar(max)",
                unicode: false,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PersonalWorkshopIds",
                schema: "dbo",
                table: "WorkReportSetting");

            migrationBuilder.DropColumn(
                name: "DayMode",
                schema: "dbo",
                table: "WorkReportItem");

            migrationBuilder.DropColumn(
                name: "MinutesPerDay",
                schema: "dbo",
                table: "WorkReportItem");

            migrationBuilder.DropColumn(
                name: "WorkDates",
                schema: "dbo",
                table: "WorkReportItem");

            migrationBuilder.DropColumn(
                name: "DayMode",
                schema: "dbo",
                table: "WorkPlanItem");

            migrationBuilder.DropColumn(
                name: "MinutesPerDay",
                schema: "dbo",
                table: "WorkPlanItem");

            migrationBuilder.DropColumn(
                name: "WorkDates",
                schema: "dbo",
                table: "WorkPlanItem");
        }
    }
}
