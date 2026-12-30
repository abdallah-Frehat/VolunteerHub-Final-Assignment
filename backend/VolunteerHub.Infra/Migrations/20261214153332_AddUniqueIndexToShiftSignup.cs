using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VolunteerHub.Infra.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueIndexToShiftSignup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ShiftSignups_ShiftId",
                table: "ShiftSignups");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSignups_ShiftId_UserId",
                table: "ShiftSignups",
                columns: new[] { "ShiftId", "UserId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ShiftSignups_ShiftId_UserId",
                table: "ShiftSignups");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSignups_ShiftId",
                table: "ShiftSignups",
                column: "ShiftId");
        }
    }
}
