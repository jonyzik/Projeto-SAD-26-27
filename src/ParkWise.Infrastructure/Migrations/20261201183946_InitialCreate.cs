using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ParkWise.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EvaluationCriteria",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EvaluationCriteria", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TechnologyParks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    District = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    City = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    MonthlyRentPerSquareMetre = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TechnologyParks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ParkEvaluations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TechnologyParkId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvaluationCriterionId = table.Column<int>(type: "int", nullable: false),
                    Score = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParkEvaluations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParkEvaluations_EvaluationCriteria_EvaluationCriterionId",
                        column: x => x.EvaluationCriterionId,
                        principalTable: "EvaluationCriteria",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ParkEvaluations_TechnologyParks_TechnologyParkId",
                        column: x => x.TechnologyParkId,
                        principalTable: "TechnologyParks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Simulations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RequiredAreaSquareMetres = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    ContractDurationMonths = table.Column<int>(type: "int", nullable: false),
                    ConsistencyRatio = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Simulations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Simulations_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AhpComparisons",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SimulationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeftCriterionId = table.Column<int>(type: "int", nullable: false),
                    RightCriterionId = table.Column<int>(type: "int", nullable: false),
                    PreferenceValue = table.Column<decimal>(type: "decimal(12,8)", precision: 12, scale: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AhpComparisons", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AhpComparisons_EvaluationCriteria_LeftCriterionId",
                        column: x => x.LeftCriterionId,
                        principalTable: "EvaluationCriteria",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AhpComparisons_EvaluationCriteria_RightCriterionId",
                        column: x => x.RightCriterionId,
                        principalTable: "EvaluationCriteria",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AhpComparisons_Simulations_SimulationId",
                        column: x => x.SimulationId,
                        principalTable: "Simulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SimulationCriterionWeights",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SimulationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvaluationCriterionId = table.Column<int>(type: "int", nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(12,8)", precision: 12, scale: 8, nullable: false),
                    Importance = table.Column<int>(type: "int", nullable: false),
                    IsMandatory = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SimulationCriterionWeights", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SimulationCriterionWeights_EvaluationCriteria_EvaluationCriterionId",
                        column: x => x.EvaluationCriterionId,
                        principalTable: "EvaluationCriteria",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SimulationCriterionWeights_Simulations_SimulationId",
                        column: x => x.SimulationId,
                        principalTable: "Simulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SimulationResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SimulationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TechnologyParkId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Ranking = table.Column<int>(type: "int", nullable: false),
                    Score = table.Column<decimal>(type: "decimal(12,8)", precision: 12, scale: 8, nullable: false),
                    IsEligible = table.Column<bool>(type: "bit", nullable: false),
                    ExclusionReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    EstimatedMonthlyCost = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: true),
                    EstimatedContractCost = table.Column<decimal>(type: "decimal(16,2)", precision: 16, scale: 2, nullable: true),
                    Strengths = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Weaknesses = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SimulationResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SimulationResults_Simulations_SimulationId",
                        column: x => x.SimulationId,
                        principalTable: "Simulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SimulationResults_TechnologyParks_TechnologyParkId",
                        column: x => x.TechnologyParkId,
                        principalTable: "TechnologyParks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "EvaluationCriteria",
                columns: new[] { "Id", "Kind", "Name" },
                values: new object[,]
                {
                    { 1, 1, "Rececionista" },
                    { 2, 2, "Rede Wi-Fi" },
                    { 3, 3, "Salas para reuniões" },
                    { 4, 4, "Parque de estacionamento" },
                    { 5, 5, "Transportes públicos" },
                    { 6, 6, "Cantina ou restaurante" },
                    { 7, 7, "Área de lazer" },
                    { 8, 8, "Climatização nas salas" },
                    { 9, 9, "Preço competitivo da área alugada, por m²" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_TechnologyParks_Name",
                table: "TechnologyParks",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AhpComparisons_LeftCriterionId",
                table: "AhpComparisons",
                column: "LeftCriterionId");

            migrationBuilder.CreateIndex(
                name: "IX_AhpComparisons_RightCriterionId",
                table: "AhpComparisons",
                column: "RightCriterionId");

            migrationBuilder.CreateIndex(
                name: "IX_AhpComparisons_SimulationId_LeftCriterionId_RightCriterionId",
                table: "AhpComparisons",
                columns: new[] { "SimulationId", "LeftCriterionId", "RightCriterionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EvaluationCriteria_Kind",
                table: "EvaluationCriteria",
                column: "Kind",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParkEvaluations_EvaluationCriterionId",
                table: "ParkEvaluations",
                column: "EvaluationCriterionId");

            migrationBuilder.CreateIndex(
                name: "IX_ParkEvaluations_TechnologyParkId_EvaluationCriterionId",
                table: "ParkEvaluations",
                columns: new[] { "TechnologyParkId", "EvaluationCriterionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SimulationCriterionWeights_EvaluationCriterionId",
                table: "SimulationCriterionWeights",
                column: "EvaluationCriterionId");

            migrationBuilder.CreateIndex(
                name: "IX_SimulationCriterionWeights_SimulationId_EvaluationCriterionId",
                table: "SimulationCriterionWeights",
                columns: new[] { "SimulationId", "EvaluationCriterionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SimulationResults_SimulationId_TechnologyParkId",
                table: "SimulationResults",
                columns: new[] { "SimulationId", "TechnologyParkId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SimulationResults_TechnologyParkId",
                table: "SimulationResults",
                column: "TechnologyParkId");

            migrationBuilder.CreateIndex(
                name: "IX_Simulations_CreatedAtUtc",
                table: "Simulations",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Simulations_UserId",
                table: "Simulations",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AhpComparisons");

            migrationBuilder.DropTable(
                name: "ParkEvaluations");

            migrationBuilder.DropTable(
                name: "SimulationCriterionWeights");

            migrationBuilder.DropTable(
                name: "SimulationResults");

            migrationBuilder.DropTable(
                name: "EvaluationCriteria");

            migrationBuilder.DropTable(
                name: "Simulations");

            migrationBuilder.DropTable(
                name: "TechnologyParks");

            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}
