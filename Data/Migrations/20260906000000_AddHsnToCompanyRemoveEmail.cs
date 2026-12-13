using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InvoicePro.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddHsnToCompanyRemoveEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The HSN column addition is handled in BillingDbContext.EnsureHsnColumnAsync
            // which runs after MigrateAsync and uses IF NOT EXISTS logic via pragma_table_info.
            // This migration record simply marks the intent in the history table.
            // Email column is left in place — SQLite < 3.35 does not support DROP COLUMN.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No-op — SQLite cannot drop columns.
        }
    }
}
