using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Usage.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUsageAggregates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UsageAggregates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Granularity = table.Column<int>(type: "integer", nullable: false),
                    Period = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TotalCalls = table.Column<long>(type: "bigint", nullable: false),
                    AllowedCalls = table.Column<long>(type: "bigint", nullable: false),
                    DeniedCalls = table.Column<long>(type: "bigint", nullable: false),
                    ComputedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsageAggregates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UsageAggregates_TenantId_Granularity_Period",
                table: "UsageAggregates",
                columns: new[] { "TenantId", "Granularity", "Period" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UsageAggregates_TenantId_Period",
                table: "UsageAggregates",
                columns: new[] { "TenantId", "Period" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UsageAggregates");
        }
    }
}
