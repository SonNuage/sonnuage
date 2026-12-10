using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SonNuage.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class VolumeNormalization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NormalizeVolume",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<double>(
                name: "Loudness",
                table: "AudioFeatures",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LoudnessVersion",
                table: "AudioFeatures",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NormalizeVolume",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Loudness",
                table: "AudioFeatures");

            migrationBuilder.DropColumn(
                name: "LoudnessVersion",
                table: "AudioFeatures");
        }
    }
}
