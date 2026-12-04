using DigitalObstacleReport.Data;
using DigitalObstacleReport.Models;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DigitalObstacleReport.Tests
{
    /// <summary>
    /// Tester den felles sorterings- og søkelogikken som brukes av alle rapportlistene.
    /// </summary>
    public class ReportListQueriesTests
    {
        private static readonly List<ReportListItem> Items = new()
        {
            new ReportListItem { Id = 1, CreatedAt = new DateTime(2025, 11, 19), Sender = "pilot@nla.no", OrganizationName = "NLA", ObstacleType = "Crane", Status = ReportStatus.Pending, ObstacleLocation = "{\"type\":\"Point\",\"coordinates\":[8.0,58.1]}" },
            new ReportListItem { Id = 2, CreatedAt = new DateTime(2025, 10, 2), Sender = "anna@mil.no", OrganizationName = "Luftforsvaret", ObstacleType = "Mast", Status = ReportStatus.Approved, ObstacleLocation = "{\"type\":\"LineString\",\"coordinates\":[[8.0,58.1],[8.1,58.2]]}" },
            new ReportListItem { Id = 13, CreatedAt = new DateTime(2025, 12, 1), Sender = "bob@politiet.no", OrganizationName = null, ObstacleType = null, Status = ReportStatus.Rejected }
        };

        // Hva: sikrer at hver gyldig kolonne sorterer stigende og synkende.
        // Hvorfor: alle fire rapportlister bruker denne metoden via klikkbare kolonneoverskrifter.
        [Theory]
        [InlineData("id", "asc", new[] { 1, 2, 13 })]
        [InlineData("id", "desc", new[] { 13, 2, 1 })]
        [InlineData("CreatedAt", "asc", new[] { 2, 1, 13 })]
        [InlineData("createdat", "desc", new[] { 13, 1, 2 })]
        [InlineData("sender", "asc", new[] { 2, 13, 1 })]
        [InlineData("organizationname", "asc", new[] { 13, 2, 1 })]
        [InlineData("obstacletype", "desc", new[] { 2, 1, 13 })]
        [InlineData("status", "asc", new[] { 2, 1, 13 })]
        public void SortBy_SortsByColumnAndDirection(string sortBy, string sortOrder, int[] expectedIds)
        {
            var result = Items.AsQueryable().SortBy(sortBy, sortOrder).Select(r => r.Id).ToArray();

            Assert.Equal(expectedIds, result);
        }

        // Hva: sikrer at ukjent eller manglende kolonne gir nyeste rapport først.
        // Hvorfor: sortBy kommer fra URL-en og kan være hva som helst.
        [Theory]
        [InlineData(null, null)]
        [InlineData("", "asc")]
        [InlineData("DROP TABLE reports", "asc")]
        public void SortBy_UnknownColumn_DefaultsToNewestFirst(string? sortBy, string? sortOrder)
        {
            var result = Items.AsQueryable().SortBy(sortBy, sortOrder).Select(r => r.Id).ToArray();

            Assert.Equal(new[] { 13, 1, 2 }, result);
        }

        // Hva: sikrer at søket treffer hvert felt, uten hensyn til store/små bokstaver.
        // Hvorfor: søkefeltet i listene skal finne rapporter uansett hvilken kolonne verdien står i.
        [Theory]
        [InlineData("13", new[] { 13 })]
        [InlineData("ANNA@", new[] { 2 })]
        [InlineData("luftforsvaret", new[] { 2 })]
        [InlineData("crane", new[] { 1 })]
        [InlineData("nov 19", new[] { 1 })]
        [InlineData("2025", new[] { 1, 2, 13 })]
        [InlineData("rejected", new[] { 13 })]
        [InlineData("linestring", new[] { 2 })]
        [InlineData("  mast  ", new[] { 2 })]
        public void Search_MatchesEachFieldCaseInsensitively(string search, int[] expectedIds)
        {
            var result = Items.Search(search).Select(r => r.Id).ToArray();

            Assert.Equal(expectedIds, result);
        }

        // Hva: sikrer at tomt søk returnerer alle rapporter i uendret rekkefølge.
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Search_EmptyTerm_ReturnsAllInOriginalOrder(string? search)
        {
            var result = Items.Search(search).Select(r => r.Id).ToArray();

            Assert.Equal(new[] { 1, 2, 13 }, result);
        }

        // Hva: sikrer at søk uten treff gir tom liste, ikke feil.
        [Fact]
        public void Search_NoMatch_ReturnsEmptyList()
        {
            Assert.Empty(Items.Search("helicopter"));
        }

        // Hva: sikrer at projeksjonen henter avsender og organisasjon, og tåler manglende bruker/organisasjon.
        // Hvorfor: rapporter kan mangle bruker (slettet konto), og brukere kan mangle organisasjon.
        [Fact]
        public async Task ToListItems_ResolvesSenderAndOrganization()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase("ReportListQueries_ToListItems")
                .Options;
            await using var db = new ApplicationDbContext(options);
            db.Organizations.Add(new Organization { Id = 1, Name = "NLA" });
            db.Users.Add(new ApplicationUser { Id = "with-org", Email = "pilot@nla.no", OrganizationId = 1 });
            db.Users.Add(new ApplicationUser { Id = "without-org", UserName = "solo" });
            db.Reports.Add(new Report { Id = 1, UserId = "with-org", Status = ReportStatus.Pending });
            db.Reports.Add(new Report { Id = 2, UserId = "without-org", Status = ReportStatus.Pending });
            db.Reports.Add(new Report { Id = 3, UserId = null, Status = ReportStatus.Pending });
            await db.SaveChangesAsync();

            var items = await db.Reports.ToListItems(db).OrderBy(r => r.Id).ToListAsync();

            Assert.Equal(("pilot@nla.no", "NLA"), (items[0].Sender, items[0].OrganizationName));
            Assert.Equal(("solo", (string?)null), (items[1].Sender, items[1].OrganizationName));
            Assert.Equal(("(unknown)", (string?)null), (items[2].Sender, items[2].OrganizationName));
        }
    }
}
