using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlanMi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConsentTexts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TextVersion",
                table: "ConsentRecords");

            migrationBuilder.AddColumn<Guid>(
                name: "ExplicitConsentTextId",
                table: "ConsentRecords",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InformationNoticeTextId",
                table: "ConsentRecords",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ConsentTexts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClinicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Body_Tr = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: true),
                    Body_En = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: true),
                    TemplateVersion = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    PublishedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsentTexts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConsentTexts_Clinics_ClinicId",
                        column: x => x.ClinicId,
                        principalTable: "Clinics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConsentTexts_Users_PublishedByUserId",
                        column: x => x.PublishedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_ExplicitConsentTextId",
                table: "ConsentRecords",
                column: "ExplicitConsentTextId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_InformationNoticeTextId",
                table: "ConsentRecords",
                column: "InformationNoticeTextId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsentTexts_ClinicId",
                table: "ConsentTexts",
                column: "ClinicId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsentTexts_ClinicId_Kind_Version",
                table: "ConsentTexts",
                columns: new[] { "ClinicId", "Kind", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsentTexts_PublishedByUserId",
                table: "ConsentTexts",
                column: "PublishedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_ConsentRecords_ConsentTexts_ExplicitConsentTextId",
                table: "ConsentRecords",
                column: "ExplicitConsentTextId",
                principalTable: "ConsentTexts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ConsentRecords_ConsentTexts_InformationNoticeTextId",
                table: "ConsentRecords",
                column: "InformationNoticeTextId",
                principalTable: "ConsentTexts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ConsentRecords_ConsentTexts_ExplicitConsentTextId",
                table: "ConsentRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_ConsentRecords_ConsentTexts_InformationNoticeTextId",
                table: "ConsentRecords");

            migrationBuilder.DropTable(
                name: "ConsentTexts");

            migrationBuilder.DropIndex(
                name: "IX_ConsentRecords_ExplicitConsentTextId",
                table: "ConsentRecords");

            migrationBuilder.DropIndex(
                name: "IX_ConsentRecords_InformationNoticeTextId",
                table: "ConsentRecords");

            migrationBuilder.DropColumn(
                name: "ExplicitConsentTextId",
                table: "ConsentRecords");

            migrationBuilder.DropColumn(
                name: "InformationNoticeTextId",
                table: "ConsentRecords");

            migrationBuilder.AddColumn<string>(
                name: "TextVersion",
                table: "ConsentRecords",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);
        }
    }
}
