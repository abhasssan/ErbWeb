namespace ErbWeb.Components.Shared;

/// <summary>One signature box on a printed document (PaperSheet.Signers): the role, and the person and date when known.</summary>
public sealed record PaperSigner(string Role, string? Name = null, DateTime? Date = null, string? Note = null, byte[]? Image = null);
