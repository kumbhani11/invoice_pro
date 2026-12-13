using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InvoicePro.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCreditNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CreditNotes",
                columns: table => new
                {
                    Id                   = table.Column<int>(type: "INTEGER", nullable: false)
                                               .Annotation("Sqlite:Autoincrement", true),
                    CreditNoteNumber     = table.Column<string>(type: "TEXT", nullable: false),
                    CreditNoteDate       = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CustomerName         = table.Column<string>(type: "TEXT", nullable: false),
                    CustomerGSTIN        = table.Column<string>(type: "TEXT", nullable: false),
                    CustomerPhone        = table.Column<string>(type: "TEXT", nullable: false),
                    CustomerAddress      = table.Column<string>(type: "TEXT", nullable: false),
                    CustomerState        = table.Column<string>(type: "TEXT", nullable: false),
                    CustomerStateCode    = table.Column<string>(type: "TEXT", nullable: false),
                    ShippingName         = table.Column<string>(type: "TEXT", nullable: false),
                    ShippingAddress      = table.Column<string>(type: "TEXT", nullable: false),
                    ShippingGSTIN        = table.Column<string>(type: "TEXT", nullable: false),
                    ShippingState        = table.Column<string>(type: "TEXT", nullable: false),
                    ShippingStateCode    = table.Column<string>(type: "TEXT", nullable: false),
                    TotalQuantity        = table.Column<int>(type: "INTEGER", nullable: false),
                    GrossAmount          = table.Column<decimal>(type: "TEXT", nullable: false),
                    Discount             = table.Column<decimal>(type: "TEXT", nullable: false),
                    TaxableAmount        = table.Column<decimal>(type: "TEXT", nullable: false),
                    CGST                 = table.Column<decimal>(type: "TEXT", nullable: false),
                    SGST                 = table.Column<decimal>(type: "TEXT", nullable: false),
                    IGST                 = table.Column<decimal>(type: "TEXT", nullable: false),
                    RoundOff             = table.Column<decimal>(type: "TEXT", nullable: false),
                    NetAmount            = table.Column<decimal>(type: "TEXT", nullable: false),
                    IsCancelled          = table.Column<bool>(type: "INTEGER", nullable: false),
                    PrintedAmountInWords = table.Column<string>(type: "TEXT", nullable: false),
                    ReverseCharge        = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "No"),
                    TransportName        = table.Column<string>(type: "TEXT", nullable: false, defaultValue: ""),
                    DateOfSupply         = table.Column<DateTime>(type: "TEXT", nullable: false,
                                              defaultValueSql: "CURRENT_TIMESTAMP"),
                    PlaceOfSupply        = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditNotes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CreditNoteItems",
                columns: table => new
                {
                    Id           = table.Column<int>(type: "INTEGER", nullable: false)
                                       .Annotation("Sqlite:Autoincrement", true),
                    CreditNoteId = table.Column<int>(type: "INTEGER", nullable: false),
                    ProductCode  = table.Column<string>(type: "TEXT", nullable: false),
                    Description  = table.Column<string>(type: "TEXT", nullable: false),
                    Fit          = table.Column<string>(type: "TEXT", nullable: false),
                    Size         = table.Column<string>(type: "TEXT", nullable: false),
                    HSN          = table.Column<string>(type: "TEXT", nullable: false),
                    UOM          = table.Column<string>(type: "TEXT", nullable: false),
                    Quantity     = table.Column<decimal>(type: "TEXT", nullable: false),
                    Rate         = table.Column<decimal>(type: "TEXT", nullable: false),
                    TaxRate      = table.Column<decimal>(type: "TEXT", nullable: false),
                    Amount       = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditNoteItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CreditNoteItems_CreditNotes_CreditNoteId",
                        column: x => x.CreditNoteId,
                        principalTable: "CreditNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CreditNoteItems_CreditNoteId",
                table: "CreditNoteItems",
                column: "CreditNoteId");

            migrationBuilder.CreateIndex(
                name: "IX_CreditNotes_CreditNoteNumber",
                table: "CreditNotes",
                column: "CreditNoteNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "CreditNoteItems");
            migrationBuilder.DropTable(name: "CreditNotes");
        }
    }
}
