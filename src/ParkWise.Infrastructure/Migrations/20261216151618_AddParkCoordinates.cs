using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkWise.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddParkCoordinates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "TechnologyParks",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "TechnologyParks",
                type: "float",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "TechnologyParks");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "TechnologyParks");
        }
    }
}
