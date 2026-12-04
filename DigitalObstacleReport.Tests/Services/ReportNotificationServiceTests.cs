using DigitalObstacleReport.Data;
using DigitalObstacleReport.Models;
using DigitalObstacleReport.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DigitalObstacleReport.Tests
{
    public class ReportNotificationServiceTests
    {
        // Hva: sikrer at godkjenning gir et varsel til piloten med navnet på registerføreren.
        [Fact]
        public async Task AddDecisionNotification_Approved_NotifiesPilotWithProcessorEmail()
        {
            await using var db = await CreateDbAsync(nameof(AddDecisionNotification_Approved_NotifiesPilotWithProcessorEmail));
            var report = new Report { Id = 7, UserId = "pilot-1", Status = ReportStatus.Approved };

            await new ReportNotificationService(db).AddDecisionNotificationAsync(report, "registrar-1");
            await db.SaveChangesAsync();

            var notification = Assert.Single(db.Notifications);
            Assert.Equal("pilot-1", notification.UserId);
            Assert.Equal(7, notification.ReportId);
            Assert.Equal("Report #7 approved", notification.Title);
            Assert.Equal("Your report #7 has been approved by registrar@kartverket.no.", notification.Message);
            Assert.False(notification.IsRead);
        }

        // Hva: sikrer at avslag inkluderer begrunnelsen, slik at piloten vet hva som må rettes.
        [Fact]
        public async Task AddDecisionNotification_Rejected_IncludesReason()
        {
            await using var db = await CreateDbAsync(nameof(AddDecisionNotification_Rejected_IncludesReason));
            var report = new Report { Id = 8, UserId = "pilot-1", Status = ReportStatus.Rejected, RejectionReason = "Duplicate" };

            await new ReportNotificationService(db).AddDecisionNotificationAsync(report, "registrar-1");
            await db.SaveChangesAsync();

            var notification = Assert.Single(db.Notifications);
            Assert.Equal("Report #8 rejected", notification.Title);
            Assert.EndsWith("Reason: Duplicate", notification.Message);
        }

        // Hva: sikrer at varsel om sletting sendes til piloten.
        [Fact]
        public async Task AddDeletionNotification_NotifiesPilot()
        {
            await using var db = await CreateDbAsync(nameof(AddDeletionNotification_NotifiesPilot));
            var report = new Report { Id = 9, UserId = "pilot-1", Status = ReportStatus.Pending };

            await new ReportNotificationService(db).AddDeletionNotificationAsync(report, "registrar-1");
            await db.SaveChangesAsync();

            var notification = Assert.Single(db.Notifications);
            Assert.Equal("Report #9 deleted", notification.Title);
            Assert.Equal("Your report #9 has been deleted by registrar@kartverket.no.", notification.Message);
        }

        // Hva: sikrer at behandlerens brukernavn brukes når e-post mangler, og en nøytral tekst når brukeren ikke finnes.
        [Theory]
        [InlineData("no-email", "by registrar-username.")]
        [InlineData("does-not-exist", "by a registrar.")]
        [InlineData(null, "by a registrar.")]
        public async Task AddDecisionNotification_ProcessorNameFallbacks(string? processorId, string expectedEnding)
        {
            await using var db = await CreateDbAsync($"{nameof(AddDecisionNotification_ProcessorNameFallbacks)}_{processorId}");
            var report = new Report { Id = 1, UserId = "pilot-1", Status = ReportStatus.Approved };

            await new ReportNotificationService(db).AddDecisionNotificationAsync(report, processorId);
            await db.SaveChangesAsync();

            Assert.EndsWith(expectedEnding, Assert.Single(db.Notifications).Message);
        }

        // Hva: sikrer at rapporter uten eier ikke gir varsel (det finnes ingen å varsle).
        [Fact]
        public async Task Notifications_ReportWithoutOwner_AddsNothing()
        {
            await using var db = await CreateDbAsync(nameof(Notifications_ReportWithoutOwner_AddsNothing));
            var service = new ReportNotificationService(db);
            var report = new Report { Id = 1, UserId = null, Status = ReportStatus.Approved };

            await service.AddDecisionNotificationAsync(report, "registrar-1");
            await service.AddDeletionNotificationAsync(report, "registrar-1");
            await db.SaveChangesAsync();

            Assert.Empty(db.Notifications);
        }

        // Hva: sikrer at tjenesten ikke lagrer selv.
        // Hvorfor: controlleren lagrer statusendringen og varselet med én SaveChangesAsync, slik at
        //          en rapport aldri blir behandlet uten at piloten får varsel (eller omvendt).
        [Fact]
        public async Task AddDecisionNotification_DoesNotSaveUntilCallerSaves()
        {
            await using var db = await CreateDbAsync(nameof(AddDecisionNotification_DoesNotSaveUntilCallerSaves));
            var report = new Report { Id = 1, UserId = "pilot-1", Status = ReportStatus.Approved };

            await new ReportNotificationService(db).AddDecisionNotificationAsync(report, "registrar-1");

            Assert.Equal(0, await db.Notifications.CountAsync());
            Assert.Single(db.ChangeTracker.Entries<Notification>(), e => e.State == EntityState.Added);
        }

        // Hva: sikrer at det ikke kan lages et "behandlet"-varsel for en rapport som ikke er behandlet.
        [Theory]
        [InlineData(ReportStatus.Pending)]
        [InlineData(ReportStatus.Draft)]
        public async Task AddDecisionNotification_UndecidedReport_Throws(string status)
        {
            await using var db = await CreateDbAsync($"{nameof(AddDecisionNotification_UndecidedReport_Throws)}_{status}");
            var report = new Report { Id = 1, UserId = "pilot-1", Status = status };

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => new ReportNotificationService(db).AddDecisionNotificationAsync(report, "registrar-1"));
        }

        private static async Task<ApplicationDbContext> CreateDbAsync(string databaseName)
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase($"ReportNotificationService_{databaseName}")
                .Options;

            var db = new ApplicationDbContext(options);
            db.Users.Add(new ApplicationUser { Id = "registrar-1", Email = "registrar@kartverket.no", UserName = "registrar1" });
            db.Users.Add(new ApplicationUser { Id = "no-email", UserName = "registrar-username" });
            await db.SaveChangesAsync();
            return db;
        }
    }
}
