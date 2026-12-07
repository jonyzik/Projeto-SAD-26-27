using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ParkWise.Infrastructure.Persistence;

#nullable disable

namespace ParkWise.Infrastructure.Migrations;

[DbContext(typeof(ParkWiseDbContext))]
[Migration("20261203202000_AddGeographicLocationCriterion")]
public partial class AddGeographicLocationCriterion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PreferredCity",
            table: "Simulations",
            type: "nvarchar(120)",
            maxLength: 120,
            nullable: false,
            defaultValue: "");

        migrationBuilder.InsertData(
            table: "EvaluationCriteria",
            columns: new[] { "Id", "Kind", "Name" },
            values: new object[] { 10, 10, "Localização preferida (cidade)" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DeleteData(
            table: "EvaluationCriteria",
            keyColumn: "Id",
            keyValue: 10);

        migrationBuilder.DropColumn(
            name: "PreferredCity",
            table: "Simulations");
    }
}
