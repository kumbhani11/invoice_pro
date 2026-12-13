using System;
using InvoicePro.Models;
using InvoicePro.ViewModels;

namespace InvoicePro.UI;

public static class NavigationService
{
    public static Action<ViewModelBase>? NavigateTo { get; set; }
    public static Action<string>? SetStatus { get; set; }
    public static Action<string>? SetCompany { get; set; }
    public static Action<string>? SetInvoiceCount { get; set; }

    // Open company selection dialog (used for switch-company flow). Assigned by MainWindow.
    public static Func<System.Threading.Tasks.Task>? OpenCompanySelection { get; set; }

    // Opens the New Invoice tab pre-loaded with an existing invoice for editing.
    public static Func<Invoice, System.Threading.Tasks.Task>? EditInvoice { get; set; }

    // Opens the Credit Note tab pre-loaded with an existing credit note for editing.
    public static Func<InvoicePro.Models.CreditNote, System.Threading.Tasks.Task>? EditCreditNote { get; set; }
}
