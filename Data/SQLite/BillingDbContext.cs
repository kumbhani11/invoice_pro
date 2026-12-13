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
}
