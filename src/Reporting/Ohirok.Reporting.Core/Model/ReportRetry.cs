namespace Ohirok.Reporting.Model
{
    /// <summary>A failed try of a step that a step retry ran again.</summary>
    public class ReportRetryFailure
    {
        public int Attempt { get; set; }
        public string Error { get; set; } = "";
        public string? StackTrace { get; set; }
        /// <summary>What was written during this try.</summary>
        public List<ReportAttachment> Attachments { get; set; } = [];
    }

    /// <summary>A failed attempt of a retried block, with its steps as they ran.</summary>
    public class ReportBlockAttempt
    {
        public int AttemptNumber { get; set; }
        public List<ReportStep> Steps { get; set; } = [];
    }
}
