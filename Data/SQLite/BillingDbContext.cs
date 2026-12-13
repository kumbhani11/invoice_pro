using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using InvoicePro.Models;

namespace InvoicePro.Data.SQLite;

public class BillingDbContext : DbContext
{
    public static string CurrentDatabasePath { get; set; } = string.Empty;

    public DbSet<Company> Companies { get; set; } = null!;
    public DbSet<Customer> Customers { get; set; } = null!;
    public DbSet<Product> Products { get; set; } = null!;
    public DbSet<Invoice> Invoices { get; set; } = null!;
    public DbSet<InvoiceItem> InvoiceItems { get; set; } = null!;
    public DbSet<CreditNote> CreditNotes { get; set; } = null!;
    public DbSet<CreditNoteItem> CreditNoteItems { get; set; } = null!;
    public DbSet<TaxConfiguration> TaxConfigurations { get; set; } = null!;
    public DbSet<ApplicationSettings> ApplicationSettings { get; set; } = null!;

    public BillingDbContext()
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        string dbPath = string.IsNullOrEmpty(CurrentDatabasePath) ? "fallback.db" : CurrentDatabasePath;
        optionsBuilder.UseSqlite($"Data Source={dbPath}");
    }
        
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Define foreign key constraints and decimal precisions if needed
        modelBuilder.Entity<Invoice>()
            .HasMany(e => e.Items)
            .WithOne(e => e.Invoice)
            .HasForeignKey(e => e.InvoiceId)
            .IsRequired();

        modelBuilder.Entity<Invoice>()
            .HasIndex(e => e.InvoiceNumber)
            .IsUnique();

        modelBuilder.Entity<CreditNote>()
            .HasMany(e => e.Items)
            .WithOne(e => e.CreditNote)
            .HasForeignKey(e => e.CreditNoteId)
            .IsRequired();

        modelBuilder.Entity<CreditNote>()
            .HasIndex(e => e.CreditNoteNumber)
            .IsUnique();
            
        // SQLite doesn't natively support decimal precision limits like SQL Server,
        // but it's good practice for when migrations are generated.
    }

    /// <summary>
    /// Ensures the HSN column exists on the Companies table for this database.
    /// Uses pragma_table_info to guard against adding a column that already exists
    /// (SQLite ALTER TABLE has no IF NOT EXISTS syntax).
    /// Call this once after MigrateAsync completes.
    /// </summary>
    public async Task EnsureHsnColumnAsync()
    {
        try
        {
            var conn = (SqliteConnection)Database.GetDbConnection();
            if (conn.State != System.Data.ConnectionState.Open)
                await conn.OpenAsync();

            // Check if HSN column already exists
            bool hsnExists = false;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Companies') WHERE name = 'HSN';";
                var result = await cmd.ExecuteScalarAsync();
                hsnExists = Convert.ToInt64(result) > 0;
            }

            if (!hsnExists)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "ALTER TABLE Companies ADD COLUMN HSN TEXT NOT NULL DEFAULT '6203';";
                await cmd.ExecuteNonQueryAsync();
            }
        }
        catch
        {
            // Swallow — column may already exist or DB may not be open yet;
            // EF Core's own migration will handle fresh databases correctly.
        }
    }

    /// <summary>
    /// Ensures CreditNotes and CreditNoteItems tables exist with all required columns.
    /// Safe to call on existing databases — uses CREATE TABLE IF NOT EXISTS and
    /// pragma_table_info guards for each column.
    /// </summary>
    public async Task EnsureCreditNoteTablesAsync()
    {
        try
        {
            var conn = (SqliteConnection)Database.GetDbConnection();
            if (conn.State != System.Data.ConnectionState.Open)
                await conn.OpenAsync();

            // Create CreditNotes table
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS CreditNotes (
    Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    CreditNoteNumber TEXT NOT NULL DEFAULT '',
    CreditNoteDate TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CustomerName TEXT NOT NULL DEFAULT '',
    CustomerGSTIN TEXT NOT NULL DEFAULT '',
    CustomerPhone TEXT NOT NULL DEFAULT '',
    CustomerAddress TEXT NOT NULL DEFAULT '',
    CustomerState TEXT NOT NULL DEFAULT '',
    CustomerStateCode TEXT NOT NULL DEFAULT '',
    ShippingName TEXT NOT NULL DEFAULT '',
    ShippingAddress TEXT NOT NULL DEFAULT '',
    ShippingGSTIN TEXT NOT NULL DEFAULT '',
    ShippingState TEXT NOT NULL DEFAULT '',
    ShippingStateCode TEXT NOT NULL DEFAULT '',
    TotalQuantity INTEGER NOT NULL DEFAULT 0,
    GrossAmount TEXT NOT NULL DEFAULT '0',
    Discount TEXT NOT NULL DEFAULT '0',
    TaxableAmount TEXT NOT NULL DEFAULT '0',
    CGST TEXT NOT NULL DEFAULT '0',
    SGST TEXT NOT NULL DEFAULT '0',
    IGST TEXT NOT NULL DEFAULT '0',
    RoundOff TEXT NOT NULL DEFAULT '0',
    NetAmount TEXT NOT NULL DEFAULT '0',
    IsCancelled INTEGER NOT NULL DEFAULT 0,
    PrintedAmountInWords TEXT NOT NULL DEFAULT '',
    ReverseCharge TEXT NOT NULL DEFAULT 'No',
    TransportName TEXT NOT NULL DEFAULT '',
    DateOfSupply TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PlaceOfSupply TEXT NOT NULL DEFAULT '',
    OriginalInvNo TEXT NOT NULL DEFAULT ''
);";
                await cmd.ExecuteNonQueryAsync();
            }

            // Create unique index on CreditNoteNumber (IF NOT EXISTS)
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "CREATE UNIQUE INDEX IF NOT EXISTS IX_CreditNotes_CreditNoteNumber ON CreditNotes(CreditNoteNumber);";
                await cmd.ExecuteNonQueryAsync();
            }

            // Create CreditNoteItems table
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS CreditNoteItems (
    Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    CreditNoteId INTEGER NOT NULL,
    ProductCode TEXT NOT NULL DEFAULT '',
    Description TEXT NOT NULL DEFAULT '',
    Fit TEXT NOT NULL DEFAULT '',
    Size TEXT NOT NULL DEFAULT '',
    HSN TEXT NOT NULL DEFAULT '',
    UOM TEXT NOT NULL DEFAULT '',
    Quantity TEXT NOT NULL DEFAULT '0',
    Rate TEXT NOT NULL DEFAULT '0',
    TaxRate TEXT NOT NULL DEFAULT '0',
    Amount TEXT NOT NULL DEFAULT '0',
    CONSTRAINT FK_CreditNoteItems_CreditNotes_CreditNoteId
        FOREIGN KEY (CreditNoteId) REFERENCES CreditNotes(Id) ON DELETE CASCADE
);";
                await cmd.ExecuteNonQueryAsync();
            }

            // Index on CreditNoteId
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "CREATE INDEX IF NOT EXISTS IX_CreditNoteItems_CreditNoteId ON CreditNoteItems(CreditNoteId);";
                await cmd.ExecuteNonQueryAsync();
            }

            // Ensure OriginalInvNo column exists on older CreditNotes tables
            await EnsureColumnAsync(conn, "CreditNotes", "OriginalInvNo",
                "ALTER TABLE CreditNotes ADD COLUMN OriginalInvNo TEXT NOT NULL DEFAULT '';");
        }
        catch
        {
            // Swallow — do not crash startup if anything goes wrong
        }
    }

    private static async Task EnsureColumnAsync(SqliteConnection conn, string table, string column, string alterSql)
    {
        try
        {
            bool exists = false;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}';";
                var result = await cmd.ExecuteScalarAsync();
                exists = Convert.ToInt64(result) > 0;
            }
            if (!exists)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = alterSql;
                await cmd.ExecuteNonQueryAsync();
            }
        }
        catch { }
    }
}
