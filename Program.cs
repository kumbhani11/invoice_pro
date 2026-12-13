using Avalonia;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using InvoicePro.Data.SQLite;

namespace InvoicePro;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        var indianCulture = new CultureInfo("en-IN");
        CultureInfo.CurrentCulture = indianCulture;
        CultureInfo.CurrentUICulture = indianCulture;
        CultureInfo.DefaultThreadCurrentCulture = indianCulture;
        CultureInfo.DefaultThreadCurrentUICulture = indianCulture;

        QuestPDF.Settings.License = LicenseType.Community;

        // Register Noto Sans for ₹ symbol support in PDF output
        var fontPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "NotoSans-Regular.ttf");
        if (File.Exists(fontPath))
            FontManager.RegisterFont(File.OpenRead(fontPath));

        var boldFontPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "NotoSans-Bold.ttf");
        if (File.Exists(boldFontPath))
            FontManager.RegisterFont(File.OpenRead(boldFontPath));

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appFolder = Path.Combine(appData, "InvoicePro");
        Directory.CreateDirectory(appFolder);
        BillingDbContext.CurrentDatabasePath = Path.Combine(appFolder, "billing.db");

        var runTests = Environment.GetEnvironmentVariable("INVOICEPRO_RUN_TESTS");
        if (!string.IsNullOrEmpty(runTests) && runTests != "0")
        {
            // Run internal tests and exit
            var code = TestRunner.RunAll();
            Environment.Exit(code);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
