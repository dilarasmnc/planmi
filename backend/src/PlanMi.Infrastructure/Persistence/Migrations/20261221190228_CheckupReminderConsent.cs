using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlanMi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CheckupReminderConsent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 4.1 kararı değişti: kontrol hatırlatması ticari elektronik ileti sayılabileceği için varsayılan KAPALI ve yalnızca onay
            // veren hastalara gider. Henüz canlıda klinik yok; mevcut tüm klinikler kapalıya alınır (klinik isterse ayarlardan açar).
            migrationBuilder.AlterColumn<bool>(
                name: "CheckupReminderEnabled", table: "Clinics", type: "bit", nullable: false, defaultValue: false,
                oldClrType: typeof(bool), oldType: "bit", oldDefaultValue: true);
            migrationBuilder.Sql("UPDATE [Clinics] SET [CheckupReminderEnabled] = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<bool>(
                name: "CheckupReminderEnabled", table: "Clinics", type: "bit", nullable: false, defaultValue: true,
                oldClrType: typeof(bool), oldType: "bit", oldDefaultValue: false);
        }
    }
}
