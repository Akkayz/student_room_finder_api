using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace student_room_finder_api.Migrations
{
    /// <inheritdoc />
    public partial class AddDeletedAtToListings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "deleted_at",
                table: "listings",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "deleted_at",
                table: "listings");
        }
    }
}
