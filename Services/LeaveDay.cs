namespace ErbWeb.Services
{
   
    /// <summary>One approved leave day of a timesheet: the kind of leave, and the hours of a normal working day.</summary>
    public sealed record LeaveDay(string Type, decimal Hours);
}
 