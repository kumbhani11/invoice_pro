using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Microsoft.EntityFrameworkCore;
using InvoicePro.Data.SQLite;
using InvoicePro.Models;

namespace InvoicePro.UI.Backup;

public partial class BackupView : UserControl
{
    private static readonly string[] DbFileNames = {
        "AVANI_ENTERPRISE.db",
        "HARDIKA_CREATION.db"
    };

    public BackupView()
    {
        InitializeComponent();
    }

    private static string AppFolder()
    {
        // Primary: derive from the currently-open database path (always correct)
        var current = BillingDbContext.CurrentDatabasePath;
        if (!string.IsNullOrWhiteSpace(current) && File.Exists(current))
            return Path.GetDirectoryName(current)!;

        // Fallback: standard app-data path
        var path = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(path, "InvoicePro");
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = error
            ? Avalonia.Media.Brushes.Red
            : Avalonia.Media.Brushes.Green;
    }

    // ── Export ALL companies → single .zip saved to Downloads ────────────
    private void OnExportAllClicked(object? sender, RoutedEventArgs e)
    {
        try
        {
            // Try Downloads folder, fall back to Desktop, then AppFolder
            string downloads = TryGetWritableFolder(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                AppFolder());

            var fileName = $"InvoicePro_Export_{DateTime.Now:yyyyMMdd_HHmm}.zip";
            var destPath = Path.Combine(downloads, fileName);
            var folder   = AppFolder();

            // Delete existing file if it exists (same-minute re-export)
            if (File.Exists(destPath)) File.Delete(destPath);

            int found = 0;
            using (var zip = ZipFile.Open(destPath, ZipArchiveMode.Create))
            {
                foreach (var dbName in DbFileNames)
                {
                    var dbPath = Path.Combine(folder, dbName);
                    if (File.Exists(dbPath))
                    {
                        zip.CreateEntryFromFile(dbPath, dbName, CompressionLevel.Optimal);
                        found++;
                    }
                }
            }

            if (found == 0)
            {
                File.Delete(destPath);
                SetStatus("No company databases found to export.\nExpected location: " + folder, error: true);
                return;
            }

            SetStatus($"✓ Exported {found} company database(s).\nFile saved to:\n{destPath}");
        }
        catch (Exception ex)
        {
            SetStatus($"Export failed: {ex.GetType().Name}: {ex.Message}", error: true);
        }
    }

    // ── Single company backup — saves directly to Downloads ───────────────
    private void OnBackupClicked(object? sender, RoutedEventArgs e)
    {
        try
        {
            var src = BillingDbContext.CurrentDatabasePath;
            if (string.IsNullOrWhiteSpace(src) || !File.Exists(src))
            {
                SetStatus("No active company database found. Open a company first.", error: true);
                return;
            }

            string downloads = TryGetWritableFolder(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                AppFolder());

            var companyName = Path.GetFileNameWithoutExtension(src);
            var fileName    = $"{companyName}_Backup_{DateTime.Now:yyyyMMdd_HHmm}.db";
            var destPath    = Path.Combine(downloads, fileName);

            File.Copy(src, destPath, overwrite: true);
            SetStatus($"✓ Backup saved to:\n{destPath}");
        }
        catch (Exception ex)
        {
            SetStatus($"Backup failed: {ex.GetType().Name}: {ex.Message}", error: true);
        }
    }

    /// <summary>Returns the first folder that exists and is writable.</summary>
    private static string TryGetWritableFolder(params string[] candidates)
    {
        foreach (var folder in candidates)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(folder))
                {
                    if (!Directory.Exists(folder))
                        Directory.CreateDirectory(folder);
                    return folder;
                }
            }
            catch { }
        }
        return Path.GetTempPath();
    }

    private async void OnRestoreClicked(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Database Backup to Restore",
            AllowMultiple = false
        });
        if (files == null || files.Count == 0) return;

        try
        {
            await using var s = await files[0].OpenReadAsync();
            await using var d = File.Create(BillingDbContext.CurrentDatabasePath);
            await s.CopyToAsync(d);
            SetStatus("Restore completed. Please restart the application.", error: true);
        }
        catch (Exception ex) { SetStatus("Error: " + ex.Message, error: true); }
    }

    // ── Import Replace — overwrite both DBs from zip ──────────────────────
    private async void OnImportReplaceClicked(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Export File to Restore",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("ZIP Archive") { Patterns = new[] { "*.zip" } } }
        });
        if (files == null || files.Count == 0) return;

        try
        {
            var folder = AppFolder();
            var tmpZip = Path.Combine(Path.GetTempPath(), $"invoicepro_import_{Guid.NewGuid():N}.zip");

            await using (var src = await files[0].OpenReadAsync())
            await using (var dst = File.Create(tmpZip))
                await src.CopyToAsync(dst);

            using var zip = ZipFile.OpenRead(tmpZip);
            int count = 0;
            foreach (var entry in zip.Entries)
            {
                if (DbFileNames.Contains(entry.Name))
                {
                    entry.ExtractToFile(Path.Combine(folder, entry.Name), overwrite: true);
                    count++;
                }
            }

            File.Delete(tmpZip);
            SetStatus($"Import complete. {count} database(s) replaced. Please restart the app.", error: true);
        }
        catch (Exception ex) { SetStatus("Import failed: " + ex.Message, error: true); }
    }

    // ── Import Merge — add missing invoices/CNs without overwriting ───────
    private async void OnImportMergeClicked(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Export File to Merge",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("ZIP Archive") { Patterns = new[] { "*.zip" } } }
        });
        if (files == null || files.Count == 0) return;

        try
        {
            var folder    = AppFolder();
            var tmpFolder = Path.Combine(Path.GetTempPath(), $"invoicepro_merge_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpFolder);

            // Extract zip to temp folder
            var tmpZip = Path.Combine(tmpFolder, "import.zip");
            await using (var src = await files[0].OpenReadAsync())
            await using (var dst = File.Create(tmpZip))
                await src.CopyToAsync(dst);

            using (var zip = ZipFile.OpenRead(tmpZip))
                foreach (var entry in zip.Entries)
                    if (DbFileNames.Contains(entry.Name))
                        entry.ExtractToFile(Path.Combine(tmpFolder, entry.Name), overwrite: true);

            int invoicesMerged = 0, cnMerged = 0, customersMerged = 0;
            var allConflicts = new System.Collections.Generic.List<string>();

            foreach (var dbName in DbFileNames)
            {
                var localPath  = Path.Combine(folder,    dbName);
                var importPath = Path.Combine(tmpFolder, dbName);
                if (!File.Exists(importPath) || !File.Exists(localPath)) continue;

                var (inv, cn, cust, conflicts) = await MergeDatabase(localPath, importPath);
                invoicesMerged   += inv;
                cnMerged         += cn;
                customersMerged  += cust;
                allConflicts.AddRange(conflicts);
            }

            Directory.Delete(tmpFolder, recursive: true);

            var summary = $"Merge complete. Added: {invoicesMerged} invoice(s), {cnMerged} credit note(s), {customersMerged} customer(s).";
            if (allConflicts.Count > 0)
            {
                summary += $"\n\n⚠ {allConflicts.Count} CONFLICT(S) — same number existed on both sides (local kept):\n"
                         + string.Join("\n", allConflicts.Take(20));
                if (allConflicts.Count > 20)
                    summary += $"\n... and {allConflicts.Count - 20} more.";
                SetStatus(summary, error: true);
            }
            else
            {
                SetStatus(summary);
            }
        }
        catch (Exception ex) { SetStatus("Merge failed: " + ex.Message, error: true); }
    }

    /// <summary>
    /// Merges data from importDbPath into localDbPath.
    /// Only adds records that don't exist locally (by invoice number / CN number / customer GSTIN).
    /// Returns counts of records added and a list of conflicting invoice/CN numbers.
    /// </summary>
    private static async Task<(int invoices, int creditNotes, int customers, System.Collections.Generic.List<string> conflicts)> MergeDatabase(
        string localDbPath, string importDbPath)
    {
        int invAdded = 0, cnAdded = 0, custAdded = 0;
        var conflicts = new System.Collections.Generic.List<string>();

        BillingDbContext.CurrentDatabasePath = importDbPath;
        using var importDb = new BillingDbContext();

        BillingDbContext.CurrentDatabasePath = localDbPath;
        using var localDb = new BillingDbContext();

        // ── Customers ─────────────────────────────────────────────────────
        var importCustomers = await importDb.Customers.AsNoTracking().ToListAsync();
        var localGstins = (await localDb.Customers.AsNoTracking()
                              .Select(c => c.GSTIN).ToListAsync())
                              .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var c in importCustomers)
        {
            if (!localGstins.Contains(c.GSTIN))
            {
                localDb.Customers.Add(new Customer {
                    Name = c.Name, GSTIN = c.GSTIN, Phone = c.Phone,
                    Address = c.Address, State = c.State, StateCode = c.StateCode });
                custAdded++;
            }
        }
        if (custAdded > 0) await localDb.SaveChangesAsync();

        // ── Invoices ──────────────────────────────────────────────────────
        var importInvoices = await importDb.Invoices.Include(i => i.Items).AsNoTracking().ToListAsync();
        var localInvNos    = (await localDb.Invoices.AsNoTracking()
                                .Select(i => i.InvoiceNumber).ToListAsync())
                                .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var inv in importInvoices)
        {
            if (localInvNos.Contains(inv.InvoiceNumber))
            {
                // Conflict — same number exists on both sides
                conflicts.Add($"Invoice {inv.InvoiceNumber} (local kept, import skipped)");
                continue;
            }

            var newInv = new Invoice
            {
                InvoiceNumber = inv.InvoiceNumber, InvoiceDate = inv.InvoiceDate,
                CustomerName = inv.CustomerName, CustomerGSTIN = inv.CustomerGSTIN,
                CustomerPhone = inv.CustomerPhone, CustomerAddress = inv.CustomerAddress,
                CustomerState = inv.CustomerState, CustomerStateCode = inv.CustomerStateCode,
                ShippingName = inv.ShippingName, ShippingAddress = inv.ShippingAddress,
                ShippingGSTIN = inv.ShippingGSTIN, ShippingState = inv.ShippingState,
                ShippingStateCode = inv.ShippingStateCode,
                TotalQuantity = inv.TotalQuantity, GrossAmount = inv.GrossAmount,
                Discount = inv.Discount, TaxableAmount = inv.TaxableAmount,
                CGST = inv.CGST, SGST = inv.SGST, IGST = inv.IGST,
                RoundOff = inv.RoundOff, NetAmount = inv.NetAmount,
                IsCancelled = inv.IsCancelled, PrintedAmountInWords = inv.PrintedAmountInWords,
                ReverseCharge = inv.ReverseCharge, TransportName = inv.TransportName,
                DateOfSupply = inv.DateOfSupply, PlaceOfSupply = inv.PlaceOfSupply,
            };
            foreach (var item in inv.Items)
                newInv.Items.Add(new InvoiceItem {
                    ProductCode = item.ProductCode, Description = item.Description,
                    Fit = item.Fit, Size = item.Size, HSN = item.HSN, UOM = item.UOM,
                    Quantity = item.Quantity, Rate = item.Rate,
                    TaxRate = item.TaxRate, Amount = item.Amount });

            localDb.Invoices.Add(newInv);
            invAdded++;
        }
        if (invAdded > 0) await localDb.SaveChangesAsync();

        // ── Credit Notes ──────────────────────────────────────────────────
        var importCNs  = await importDb.CreditNotes.Include(c => c.Items).AsNoTracking().ToListAsync();
        var localCNNos = (await localDb.CreditNotes.AsNoTracking()
                              .Select(c => c.CreditNoteNumber).ToListAsync())
                              .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var cn in importCNs)
        {
            if (localCNNos.Contains(cn.CreditNoteNumber))
            {
                conflicts.Add($"Credit Note {cn.CreditNoteNumber} (local kept, import skipped)");
                continue;
            }

            var newCn = new InvoicePro.Models.CreditNote
            {
                CreditNoteNumber = cn.CreditNoteNumber, CreditNoteDate = cn.CreditNoteDate,
                CustomerName = cn.CustomerName, CustomerGSTIN = cn.CustomerGSTIN,
                CustomerPhone = cn.CustomerPhone, CustomerAddress = cn.CustomerAddress,
                CustomerState = cn.CustomerState, CustomerStateCode = cn.CustomerStateCode,
                ShippingName = cn.ShippingName, ShippingAddress = cn.ShippingAddress,
                ShippingGSTIN = cn.ShippingGSTIN, ShippingState = cn.ShippingState,
                ShippingStateCode = cn.ShippingStateCode, OriginalInvNo = cn.OriginalInvNo,
                TotalQuantity = cn.TotalQuantity, GrossAmount = cn.GrossAmount,
                Discount = cn.Discount, TaxableAmount = cn.TaxableAmount,
                CGST = cn.CGST, SGST = cn.SGST, IGST = cn.IGST,
                RoundOff = cn.RoundOff, NetAmount = cn.NetAmount,
                IsCancelled = cn.IsCancelled, PrintedAmountInWords = cn.PrintedAmountInWords,
                ReverseCharge = cn.ReverseCharge, TransportName = cn.TransportName,
                DateOfSupply = cn.DateOfSupply, PlaceOfSupply = cn.PlaceOfSupply,
            };
            foreach (var item in cn.Items)
                newCn.Items.Add(new CreditNoteItem {
                    ProductCode = item.ProductCode, Description = item.Description,
                    Fit = item.Fit, Size = item.Size, HSN = item.HSN, UOM = item.UOM,
                    Quantity = item.Quantity, Rate = item.Rate,
                    TaxRate = item.TaxRate, Amount = item.Amount });

            localDb.CreditNotes.Add(newCn);
            cnAdded++;
        }
        if (cnAdded > 0) await localDb.SaveChangesAsync();

        // Restore CurrentDatabasePath back to local
        BillingDbContext.CurrentDatabasePath = localDbPath;

        return (invAdded, cnAdded, custAdded, conflicts);
    }
}