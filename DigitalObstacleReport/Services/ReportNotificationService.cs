using DigitalObstacleReport.Data;
using DigitalObstacleReport.Models;
using Microsoft.EntityFrameworkCore;

namespace DigitalObstacleReport.Services
{
    /// <summary>
    /// Lager varsler til piloten når en registerfører behandler eller sletter rapporten deres.
    /// Varslene legges kun til i DbContext; kalleren lagrer med én SaveChangesAsync, slik at
    /// endringen på rapporten og varselet lagres sammen (eller ikke i det hele tatt).
    /// </summary>
    public class ReportNotificationService
    {
        private const string FallbackProcessorName = "a registrar";

        private readonly ApplicationDbContext _db;

        public ReportNotificationService(ApplicationDbContext db)
        {
            _db = db;
        }

        /// <summary>
        /// Legger til et varsel om at rapporten er godkjent eller avslått, basert på rapportens nåværende
        /// status. Avslag inkluderer begrunnelsen. Gjør ingenting hvis rapporten ikke har en eier.
        /// </summary>
        /// <param name="report">Rapporten etter at status er satt til Approved eller Rejected.</param>
        /// <param name="processedByUserId">ID-en til registerføreren/administratoren som behandlet rapporten.</param>
        public async Task AddDecisionNotificationAsync(Report report, string? processedByUserId)
        {
            if (string.IsNullOrEmpty(report.UserId))
            {
                return;
            }

            if (report.Status != ReportStatus.Approved && report.Status != ReportStatus.Rejected)
            {
                throw new InvalidOperationException(
                    $"Report #{report.Id} has status '{report.Status}'; only approved or rejected reports can be notified.");
            }

            var processedBy = await GetDisplayNameAsync(processedByUserId);
            var approved = report.Status == ReportStatus.Approved;

            Add(report.UserId, report.Id,
                title: approved ? $"Report #{report.Id} approved" : $"Report #{report.Id} rejected",
                message: approved
                    ? $"Your report #{report.Id} has been approved by {processedBy}."
                    : $"Your report #{report.Id} has been rejected by {processedBy}. Reason: {report.RejectionReason}");
        }

        /// <summary>
        /// Legger til et varsel om at rapporten er slettet. Gjør ingenting hvis rapporten ikke har en eier.
        /// </summary>
        public async Task AddDeletionNotificationAsync(Report report, string? processedByUserId)
        {
            if (string.IsNullOrEmpty(report.UserId))
            {
                return;
            }

            var processedBy = await GetDisplayNameAsync(processedByUserId);

            Add(report.UserId, report.Id,
                title: $"Report #{report.Id} deleted",
                message: $"Your report #{report.Id} has been deleted by {processedBy}.");
        }

        private void Add(string userId, int reportId, string title, string message)
        {
            _db.Notifications.Add(new Notification
            {
                UserId = userId,
                ReportId = reportId,
                Title = title,
                Message = message,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        private async Task<string> GetDisplayNameAsync(string? userId)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return FallbackProcessorName;
            }

            var user = await _db.Users
                .Where(u => u.Id == userId)
                .Select(u => new { u.Email, u.UserName })
                .FirstOrDefaultAsync();

            return user?.Email ?? user?.UserName ?? FallbackProcessorName;
        }
    }
}
