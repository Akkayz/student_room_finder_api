using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace student_room_finder_api.Migrations
{
    /// <inheritdoc />
    public partial class AddCategoryIdToListings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vietnam_locations");

            migrationBuilder.DropColumn(
                name: "price",
                table: "listings");

            migrationBuilder.AddColumn<bool>(
                name: "is_locked",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "rent_price",
                table: "listings",
                type: "numeric(15,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "display_order",
                table: "categories",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "icon_url",
                table: "categories",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                table: "categories",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "id",
                keyValue: 1,
                columns: new[] { "display_order", "icon_url", "is_active" },
                values: new object[] { 0, null, true });

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "id",
                keyValue: 2,
                columns: new[] { "display_order", "icon_url", "is_active" },
                values: new object[] { 0, null, true });

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "id",
                keyValue: 3,
                columns: new[] { "display_order", "icon_url", "is_active" },
                values: new object[] { 0, null, true });

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "id",
                keyValue: 4,
                columns: new[] { "display_order", "icon_url", "is_active" },
                values: new object[] { 0, null, true });

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "id",
                keyValue: 5,
                columns: new[] { "display_order", "icon_url", "is_active" },
                values: new object[] { 0, null, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_locked",
                table: "users");

            migrationBuilder.DropColumn(
                name: "rent_price",
                table: "listings");

            migrationBuilder.DropColumn(
                name: "display_order",
                table: "categories");

            migrationBuilder.DropColumn(
                name: "icon_url",
                table: "categories");

            migrationBuilder.DropColumn(
                name: "is_active",
                table: "categories");

            migrationBuilder.AddColumn<decimal>(
                name: "price",
                table: "listings",
                type: "numeric(15,2)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "vietnam_locations",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    parent_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    level = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vietnam_locations", x => x.id);
                    table.UniqueConstraint("AK_vietnam_locations_code", x => x.code);
                    table.ForeignKey(
                        name: "FK_vietnam_locations_vietnam_locations_parent_code",
                        column: x => x.parent_code,
                        principalTable: "vietnam_locations",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_vietnam_locations_code",
                table: "vietnam_locations",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vietnam_locations_code_type",
                table: "vietnam_locations",
                columns: new[] { "code", "type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vietnam_locations_parent_code",
                table: "vietnam_locations",
                column: "parent_code");
        }
    }
}
