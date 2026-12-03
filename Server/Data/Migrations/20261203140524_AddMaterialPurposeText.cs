using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialPurposeText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MaterialPurposeText",
                schema: "dbo",
                table: "WorkReportMaterial",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaterialPurposeText",
                schema: "dbo",
                table: "WorkPlanMaterial",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MaterialPurposeText",
                schema: "dbo",
                table: "WorkReportMaterial");

            migrationBuilder.DropColumn(
                name: "MaterialPurposeText",
                schema: "dbo",
                table: "WorkPlanMaterial");
        }
    }
}
