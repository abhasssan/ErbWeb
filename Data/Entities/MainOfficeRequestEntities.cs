namespace ErbWeb.Data.Entities;

/// <summary>
/// A request to main office (alter_40), written by a project manager of the project (or the administrator as a backup).
/// Nothing in it is copied from an issue; SourceIssueId only links back for the project managers and the administrator.
/// </summary>
public partial class MainOfficeRequest
{
    public int RequestId { get; set; }
    public string RequestNumber { get; set; } = null!;
    public int ProjectId { get; set; }
    public int? SourceIssueId { get; set; }
    public string Title { get; set; } = null!;
    public string Problem { get; set; } = null!;
    public string Needed { get; set; } = null!;
    /// <summary>Normal or Urgent.</summary>
    public string Priority { get; set; } = "Normal";
    public DateOnly? NeededBy { get; set; }
    /// <summary>Open, Answered, Closed or Reopened.</summary>
    public string Status { get; set; } = "Open";
    public int SentById { get; set; }
    public bool SentByAdmin { get; set; }
    public DateTime SentAt { get; set; }
    public int RecipientId { get; set; }
    public DateTime? AnsweredAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int? ClosedById { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>A reply, an answer, a reassignment, closing or reopening of a request (alter_40).</summary>
public partial class MainOfficeRequestMessage
{
    public int MessageId { get; set; }
    public int RequestId { get; set; }
    public int UserId { get; set; }
    /// <summary>Reply, Answer, Reassign, Close or Reopen.</summary>
    public string Kind { get; set; } = "Reply";
    public string Body { get; set; } = null!;
    /// <summary>Reassign: the new receiver.</summary>
    public int? ToUserId { get; set; }
    /// <summary>Reassign: the receiver before.</summary>
    public int? FromUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>A file or a voice note of a request or of one of its messages (alter_40).</summary>
public partial class MainOfficeRequestFile
{
    public int FileId { get; set; }
    public int RequestId { get; set; }
    public int? MessageId { get; set; }
    /// <summary>File or Voice.</summary>
    public string Kind { get; set; } = "File";
    public string FileName { get; set; } = null!;
    public string FilePath { get; set; } = null!;
    public string? MimeType { get; set; }
    public short? DurationSeconds { get; set; }
    public int? SizeBytes { get; set; }
    public int UploadedById { get; set; }
    public DateTime UploadedAt { get; set; }
    public bool IsVoice => Kind == "Voice";
}
