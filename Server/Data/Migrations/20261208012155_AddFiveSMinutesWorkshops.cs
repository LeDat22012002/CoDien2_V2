using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFiveSMinutesWorkshops : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FiveSMinutesWorkshopIds",
                schema: "dbo",
                table: "WorkReportSetting",
                type: "varchar(max)",
                unicode: false,
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FiveSMinutesWorkshopIds",
                schema: "dbo",
                table: "WorkReportSetting");
        }
    }
}
