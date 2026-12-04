using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;
using DigitalObstacleReport.Controllers;
using DigitalObstacleReport.Data;
using DigitalObstacleReport.Models;
using DigitalObstacleReport.Services;
using Xunit;

namespace DigitalObstacleReport.Tests
{
    /// <summary>
    /// Utkast er private for piloten som skrev dem. Tidligere kunne alle innloggede brukere liste og åpne
    /// andres utkast, og registerførere kunne godkjenne et utkast som aldri var sendt inn.
    /// Testene seeder to rapporter fra pilot-1 i org 1: rapport 1 (Pending) og rapport 2 (Draft).
    /// </summary>
    public class DraftPrivacyTests
    {
        // Hva: sikrer at oversikten over alle rapporter ikke viser utkast.
        [Fact]
        public async Task ReportsIndex_ExcludesDrafts()
        {
            await using var db = await SeedAsync(nameof(ReportsIndex_ExcludesDrafts));
            var controller = CreateReportsController(db, "registrar-1", "Registrar");

            var result = await controller.Index();

            var items = Assert.IsAssignableFrom<IEnumerable<ReportListItem>>(Assert.IsType<ViewResult>(result).Model);
            Assert.Equal(new[] { 1 }, items.Select(r => r.Id));
        }

        // Hva: sikrer at en annen pilot ikke kan åpne et utkast via direkte URL.
        [Fact]
        public async Task ReportsDetails_OtherUsersDraft_ReturnsNotFound()
        {
            await using var db = await SeedAsync(nameof(ReportsDetails_OtherUsersDraft_ReturnsNotFound));
            var controller = CreateReportsController(db, "pilot-2", "Pilot");

            var result = await controller.Details(2);

            Assert.IsType<NotFoundResult>(result);
        }

        // Hva: sikrer at piloten fortsatt kan åpne sitt eget utkast.
        [Fact]
        public async Task ReportsDetails_OwnDraft_ReturnsView()
        {
            await using var db = await SeedAsync(nameof(ReportsDetails_OwnDraft_ReturnsView));
            var controller = CreateReportsController(db, "pilot-1", "Pilot");

            var result = await controller.Details(2);

            var model = Assert.IsType<ReportDetailsViewModel>(Assert.IsType<ViewResult>(result).Model);
            Assert.Equal(2, model.Report.Id);
        }

        // Hva: sikrer at et utkast ikke kan godkjennes ved å poste ID-en direkte.
        // Hvorfor: et utkast er ikke sendt inn, og skal ikke kunne havne på kartet over godkjente hinder.
        [Fact]
        public async Task ReportsApprove_Draft_DoesNotChangeStatus()
        {
            await using var db = await SeedAsync(nameof(ReportsApprove_Draft_DoesNotChangeStatus));
            var controller = CreateReportsController(db, "registrar-1", "Registrar");

            var result = await controller.Approve(2);

            Assert.Equal("Index", Assert.IsType<RedirectToActionResult>(result).ActionName);
            Assert.Equal(ReportStatus.Draft, (await db.Reports.FindAsync(2))!.Status);
            Assert.Empty(db.Notifications);
        }

        // Hva: sikrer at et utkast ikke kan slettes av en registerfører.
        [Fact]
        public async Task ReportsDelete_Draft_DoesNotDelete()
        {
            await using var db = await SeedAsync(nameof(ReportsDelete_Draft_DoesNotDelete));
            var controller = CreateReportsController(db, "registrar-1", "Registrar");

            await controller.Delete(2);

            Assert.NotNull(await db.Reports.FindAsync(2));
        }

        // Hva: sikrer at organisasjonens rapportliste ikke viser medlemmenes utkast.
        [Fact]
        public async Task OrganizationReports_ExcludesDrafts()
        {
            await using var db = await SeedAsync(nameof(OrganizationReports_ExcludesDrafts));
            var controller = new OrganizationController(db) { ControllerContext = ContextFor("registrar-1", "Registrar") };

            var result = await controller.Reports(1);

            var items = Assert.IsAssignableFrom<IEnumerable<ReportListItem>>(Assert.IsType<ViewResult>(result).Model);
            Assert.Equal(new[] { 1 }, items.Select(r => r.Id));
        }

        // Hva: sikrer at "totalt antall rapporter" på dashbordene ikke teller utkast.
        [Fact]
        public async Task DashboardTotals_ExcludeDrafts()
        {
            await using var db = await SeedAsync(nameof(DashboardTotals_ExcludeDrafts));

            var registrar = new RegistrarController(db) { ControllerContext = ContextFor("registrar-1", "Registrar") };
            var registrarView = Assert.IsType<ViewResult>(await registrar.Index());
            Assert.Equal(1, registrarView.ViewData["ReportCount"]);

            var manager = new OrganizationManagerController(db) { ControllerContext = ContextFor("manager-1", "OrganizationManager") };
            var managerView = Assert.IsType<ViewResult>(await manager.Index());
            Assert.Equal(1, managerView.ViewData["TotalReports"]);
        }

        private static async Task<ApplicationDbContext> SeedAsync(string databaseName)
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase($"DraftPrivacy_{databaseName}")
                .Options;

            var db = new ApplicationDbContext(options);
            db.Organizations.Add(new Organization { Id = 1, Name = "NLA" });
            db.Users.Add(new ApplicationUser { Id = "pilot-1", Email = "pilot1@nla.no", OrganizationId = 1 });
            db.Users.Add(new ApplicationUser { Id = "pilot-2", Email = "pilot2@mil.no" });
            db.Users.Add(new ApplicationUser { Id = "manager-1", Email = "manager@nla.no", OrganizationId = 1 });
            db.Users.Add(new ApplicationUser { Id = "registrar-1", Email = "registrar@kartverket.no" });
            db.Reports.Add(new Report { Id = 1, UserId = "pilot-1", Status = ReportStatus.Pending, ObstacleLocation = "{}" });
            db.Reports.Add(new Report { Id = 2, UserId = "pilot-1", Status = ReportStatus.Draft, ObstacleLocation = "{}" });
            await db.SaveChangesAsync();
            return db;
        }

        private static ReportsController CreateReportsController(ApplicationDbContext db, string userId, string role)
        {
            var userManagerMock = new Mock<UserManager<ApplicationUser>>(
                Mock.Of<IUserStore<ApplicationUser>>(),
                null!, null!, null!, null!, null!, null!, null!, null!);
            userManagerMock.Setup(m => m.GetUsersInRoleAsync(It.IsAny<string>()))
                .ReturnsAsync(new List<ApplicationUser>());

            var context = ContextFor(userId, role);
            return new ReportsController(db, userManagerMock.Object, new ReportNotificationService(db))
            {
                ControllerContext = context,
                TempData = new TempDataDictionary(context.HttpContext, new MockTempDataProvider())
            };
        }

        private static ControllerContext ContextFor(string userId, string role)
        {
            return new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, userId),
                        new Claim(ClaimTypes.Role, role)
                    }, "TestAuth"))
                }
            };
        }
    }
}
