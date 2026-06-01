using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Usage.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUsageEvents : Migration
    {
        // UsageEvents is a PostgreSQL declaratively-partitioned table (monthly range
        // on "Timestamp"), which EF Core cannot model. The table, its propagating
        // indexes, the partition-creation helper, and the initial partitions are
        // therefore created with raw SQL. The EF model snapshot still describes the
        // logical table/keys/indexes so future migrations diff correctly.

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Partitioned parent. The partition key ("Timestamp") must be part of the
            // primary key and every unique index on a partitioned table.
            migrationBuilder.Sql(
                """
                CREATE TABLE "UsageEvents" (
                    "Id" uuid NOT NULL,
                    "Timestamp" timestamp with time zone NOT NULL,
                    "EventId" uuid NOT NULL,
                    "TenantId" uuid NOT NULL,
                    "ApiKeyId" uuid NOT NULL,
                    "Endpoint" character varying(2048),
                    "Allowed" boolean NOT NULL,
                    "ResponseTimeMs" integer,
                    CONSTRAINT "PK_UsageEvents" PRIMARY KEY ("Id", "Timestamp")
                ) PARTITION BY RANGE ("Timestamp");
                """);

            // Indexes on the parent propagate to every current and future partition.
            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX "IX_UsageEvents_EventId_Timestamp"
                    ON "UsageEvents" ("EventId", "Timestamp");
                """);

            migrationBuilder.Sql(
                """
                CREATE INDEX "IX_UsageEvents_TenantId_Timestamp"
                    ON "UsageEvents" ("TenantId", "Timestamp");
                """);

            // Idempotent helper: create the monthly partition covering p_month if it
            // does not already exist. Used by this migration and by the
            // partition-maintenance background worker.
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION ensure_usage_events_partition(p_month date)
                RETURNS void
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    v_start date := date_trunc('month', p_month)::date;
                    v_end   date := (date_trunc('month', p_month) + interval '1 month')::date;
                    v_name  text := format('UsageEvents_y%sm%s',
                                           to_char(v_start, 'YYYY'), to_char(v_start, 'MM'));
                BEGIN
                    EXECUTE format(
                        'CREATE TABLE IF NOT EXISTS %I PARTITION OF "UsageEvents" '
                        'FOR VALUES FROM (%L) TO (%L)',
                        v_name, v_start, v_end);
                END;
                $$;
                """);

            // Seed the current and next month so inserts work immediately; the worker
            // keeps creating future months from here on.
            migrationBuilder.Sql(
                """
                SELECT ensure_usage_events_partition(date_trunc('month', now())::date);
                SELECT ensure_usage_events_partition((date_trunc('month', now()) + interval '1 month')::date);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping the parent removes all partitions with it.
            migrationBuilder.Sql("""DROP TABLE IF EXISTS "UsageEvents";""");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS ensure_usage_events_partition(date);");
        }
    }
}
