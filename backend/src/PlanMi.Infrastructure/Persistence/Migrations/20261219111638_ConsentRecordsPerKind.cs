using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlanMi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConsentRecordsPerKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Onay kaydı: randevu başına tek satır (aydınlatma + açık rıza bayrakları) → onay türü başına ayrı satır.
            // Mevcut kayıtlar dönüştürülür: her eski satır aydınlatma satırı olur, açık rıza ayrı satır olarak eklenir.
            // 3.3 öncesi metin kimliği olmayan kayıtlar kliniğin o türdeki ilk sürümüne bağlanır (o zaman metin yoktu).
            migrationBuilder.AddColumn<int>(name: "Kind", table: "ConsentRecords", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<Guid>(name: "ConsentTextId", table: "ConsentRecords", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<bool>(name: "Granted", table: "ConsentRecords", type: "bit", nullable: false, defaultValue: false);

            migrationBuilder.Sql("""
                INSERT INTO ConsentRecords (Id, ClinicId, PatientId, AppointmentId, Channel, RecordedByUserId, IpAddress, CreatedAtUtc, Kind, Granted, ConsentTextId, InformationNoticeGiven, ExplicitConsentGiven)
                SELECT NEWID(), r.ClinicId, r.PatientId, r.AppointmentId, r.Channel, r.RecordedByUserId, r.IpAddress, r.CreatedAtUtc, 2, r.ExplicitConsentGiven,
                       COALESCE(r.ExplicitConsentTextId, (SELECT TOP 1 t.Id FROM ConsentTexts t WHERE t.ClinicId = r.ClinicId AND t.Kind = 2 ORDER BY t.Version)), 0, 0
                FROM ConsentRecords r WHERE r.Kind = 0;
                UPDATE r SET r.Kind = 1, r.Granted = r.InformationNoticeGiven,
                       r.ConsentTextId = COALESCE(r.InformationNoticeTextId, (SELECT TOP 1 t.Id FROM ConsentTexts t WHERE t.ClinicId = r.ClinicId AND t.Kind = 1 ORDER BY t.Version))
                FROM ConsentRecords r WHERE r.Kind = 0;
                """);
            // Bağlanacak metni hiç olmayan klinik yalnızca 3.3'ü hiç çalıştırmamış geliştirme veritabanında olur
            // (canlı ortam henüz yok): bu durumda dönüşüm durur, önce 3.3 sürümüyle bir kez başlatılmalıdır.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM ConsentRecords WHERE ConsentTextId IS NULL)
                    THROW 50001, 'ConsentRecords without a ConsentText: start the 3.3 release once so DbInitializer adds the texts, then migrate.', 1;
                """);

            migrationBuilder.DropForeignKey(name: "FK_ConsentRecords_ConsentTexts_ExplicitConsentTextId", table: "ConsentRecords");
            migrationBuilder.DropForeignKey(name: "FK_ConsentRecords_ConsentTexts_InformationNoticeTextId", table: "ConsentRecords");
            migrationBuilder.DropIndex(name: "IX_ConsentRecords_AppointmentId", table: "ConsentRecords");
            migrationBuilder.DropIndex(name: "IX_ConsentRecords_ExplicitConsentTextId", table: "ConsentRecords");
            migrationBuilder.DropIndex(name: "IX_ConsentRecords_InformationNoticeTextId", table: "ConsentRecords");
            migrationBuilder.DropColumn(name: "ExplicitConsentGiven", table: "ConsentRecords");
            migrationBuilder.DropColumn(name: "ExplicitConsentTextId", table: "ConsentRecords");
            migrationBuilder.DropColumn(name: "InformationNoticeTextId", table: "ConsentRecords");
            migrationBuilder.DropColumn(name: "InformationNoticeGiven", table: "ConsentRecords");

            migrationBuilder.AlterColumn<Guid>(name: "ConsentTextId", table: "ConsentRecords", type: "uniqueidentifier", nullable: false,
                oldClrType: typeof(Guid), oldType: "uniqueidentifier", oldNullable: true);

            migrationBuilder.CreateIndex(name: "IX_ConsentRecords_AppointmentId_Kind", table: "ConsentRecords", columns: new[] { "AppointmentId", "Kind" });
            migrationBuilder.CreateIndex(name: "IX_ConsentRecords_ConsentTextId", table: "ConsentRecords", column: "ConsentTextId");
            migrationBuilder.AddForeignKey(name: "FK_ConsentRecords_ConsentTexts_ConsentTextId", table: "ConsentRecords", column: "ConsentTextId",
                principalTable: "ConsentTexts", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ConsentRecords_ConsentTexts_ConsentTextId",
                table: "ConsentRecords");

            migrationBuilder.DropIndex(
                name: "IX_ConsentRecords_AppointmentId_Kind",
                table: "ConsentRecords");

            migrationBuilder.DropIndex(
                name: "IX_ConsentRecords_ConsentTextId",
                table: "ConsentRecords");

            migrationBuilder.DropColumn(
                name: "ConsentTextId",
                table: "ConsentRecords");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ConsentRecords");

            migrationBuilder.RenameColumn(
                name: "Granted",
                table: "ConsentRecords",
                newName: "InformationNoticeGiven");

            migrationBuilder.AddColumn<bool>(
                name: "ExplicitConsentGiven",
                table: "ConsentRecords",
                type: "bit",
                nullable: false,
                defaultValue: false);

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

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_AppointmentId",
                table: "ConsentRecords",
                column: "AppointmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_ExplicitConsentTextId",
                table: "ConsentRecords",
                column: "ExplicitConsentTextId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_InformationNoticeTextId",
                table: "ConsentRecords",
                column: "InformationNoticeTextId");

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
    }
}
