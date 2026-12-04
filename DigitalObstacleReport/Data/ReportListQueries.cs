using System.Globalization;
using DigitalObstacleReport.Models;

namespace DigitalObstacleReport.Data
{
    /// <summary>
    /// Felles spørringslogikk for rapportlistene (alle rapporter, ventende rapporter,
    /// pilotens egne rapporter og organisasjonsrapporter), som tidligere var kopiert i fire controllere.
    /// </summary>
    public static class ReportListQueries
    {
        /// <summary>Datoformatet som vises i listene, og som søket matcher mot.</summary>
        public const string DisplayDateFormat = "MMM dd, yyyy";

        /// <summary>
        /// Projiserer rapporter til listeelementer med avsender og organisasjon (venstre-join,
        /// så rapporter uten bruker eller organisasjon fortsatt tas med).
        /// </summary>
        public static IQueryable<ReportListItem> ToListItems(this IQueryable<Report> reports, ApplicationDbContext db)
        {
            return from r in reports
                   join u in db.Users on r.UserId equals u.Id into userJoin
                   from u in userJoin.DefaultIfEmpty()
                   join o in db.Organizations on u.OrganizationId equals o.Id into orgJoin
                   from o in orgJoin.DefaultIfEmpty()
                   select new ReportListItem
                   {
                       Id = r.Id,
                       CreatedAt = r.CreatedAt,
                       Sender = u != null ? (u.Email ?? u.UserName ?? "(unknown)") : "(unknown)",
                       OrganizationName = o != null ? o.Name : null,
                       ObstacleType = r.ObstacleType,
                       Status = r.Status,
                       ObstacleLocation = r.ObstacleLocation
                   };
        }

        /// <summary>
        /// Sorterer listen i databasen. Gyldige kolonner: id, createdat, sender, organizationname,
        /// obstacletype og status (uavhengig av store/små bokstaver). Ukjent eller manglende kolonne
        /// gir nyeste først. Rekkefølgen er stigende kun når <paramref name="sortOrder"/> er "asc".
        /// </summary>
        public static IQueryable<ReportListItem> SortBy(this IQueryable<ReportListItem> query, string? sortBy, string? sortOrder)
        {
            var ascending = string.Equals(sortOrder, "asc", StringComparison.OrdinalIgnoreCase);

            return (sortBy ?? string.Empty).ToLowerInvariant() switch
            {
                "id" => ascending ? query.OrderBy(r => r.Id) : query.OrderByDescending(r => r.Id),
                "createdat" => ascending ? query.OrderBy(r => r.CreatedAt) : query.OrderByDescending(r => r.CreatedAt),
                "sender" => ascending ? query.OrderBy(r => r.Sender) : query.OrderByDescending(r => r.Sender),
                "organizationname" => ascending ? query.OrderBy(r => r.OrganizationName ?? "") : query.OrderByDescending(r => r.OrganizationName ?? ""),
                "obstacletype" => ascending ? query.OrderBy(r => r.ObstacleType ?? "") : query.OrderByDescending(r => r.ObstacleType ?? ""),
                "status" => ascending ? query.OrderBy(r => r.Status) : query.OrderByDescending(r => r.Status),
                _ => query.OrderByDescending(r => r.CreatedAt)
            };
        }

        /// <summary>
        /// Filtrerer på fritekst mot ID, avsender, organisasjon, hindertype, dato (slik den vises,
        /// f.eks. "Nov 19, 2025"), status og lokasjon (GeoJSON, f.eks. koordinater eller "LineString"),
        /// uten hensyn til store/små bokstaver. Tomt søk returnerer alt.
        /// Kjøres i minnet etter sortering fordi datosøket bruker visningsformatet, som ikke kan
        /// oversettes til SQL. Rekkefølgen fra databasen beholdes.
        /// </summary>
        public static List<ReportListItem> Search(this IEnumerable<ReportListItem> items, string? search)
        {
            if (string.IsNullOrWhiteSpace(search))
            {
                return items.ToList();
            }

            var term = search.Trim();
            bool Matches(string? value) => value != null && value.Contains(term, StringComparison.OrdinalIgnoreCase);

            return items.Where(r =>
                    Matches(r.Id.ToString(CultureInfo.InvariantCulture)) ||
                    Matches(r.Sender) ||
                    Matches(r.OrganizationName) ||
                    Matches(r.ObstacleType) ||
                    Matches(r.CreatedAt.ToString(DisplayDateFormat, CultureInfo.InvariantCulture)) ||
                    Matches(r.Status) ||
                    Matches(r.ObstacleLocation))
                .ToList();
        }
    }
}
