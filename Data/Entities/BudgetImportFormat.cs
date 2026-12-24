namespace ErbWeb.Data.Entities;

// The BudgetImportFormats table (hand-written; mapped in ErbDbContext.Custom.cs). See ngo_procurement_alter_18_budget_import_formats.sql.

/// <summary>A saved column map for uploading budget lines from a user's own Excel file.</summary>
public partial class BudgetImportFormat
{
    public int FormatId { get; set; }

    public string FormatName { get; set; } = null!;

    /// <summary>The sheet to read; null means the first visible sheet.</summary>
    public string? SheetName { get; set; }

    /// <summary>The Excel row that holds the headings.</summary>
    public int HeadingRow { get; set; }

    /// <summary>JSON: each budget line column and the file heading it is read from, for example {"Budget code":"Code","Unit cost":"Rate"}.</summary>
    public string ColumnMap { get; set; } = null!;

    public DateTime UpdatedAt { get; set; }

    public int? UpdatedById { get; set; }
}
