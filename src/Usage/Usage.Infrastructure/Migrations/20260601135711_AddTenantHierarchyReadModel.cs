using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Usage.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantHierarchyReadModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TenantHierarchyReadModel",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    TenantType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantHierarchyReadModel", x => x.TenantId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantHierarchyReadModel_ParentId",
                table: "TenantHierarchyReadModel",
                column: "ParentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantHierarchyReadModel");
        }
    }
}
