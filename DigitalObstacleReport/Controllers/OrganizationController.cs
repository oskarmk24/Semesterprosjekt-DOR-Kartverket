using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using DigitalObstacleReport.Data;
using DigitalObstacleReport.Models;

namespace DigitalObstacleReport.Controllers
{
    /// <summary>
    /// Controller for administrasjon av organisasjoner.
    /// Støtter CRUD-operasjoner for organisasjoner og visning av rapporter fra organisasjonsmedlemmer.
    /// Liste, opprettelse og sletting krever Admin/Registrar. En OrganizationManager kan kun redigere
    /// sin egen organisasjon, og detaljer/rapporter er kun synlige for Admin/Registrar og organisasjonens medlemmer.
    /// </summary>
    [Authorize]
    public class OrganizationController : Controller
    {
        private readonly ApplicationDbContext _context;

        /// <summary>
        /// Initialiserer controlleren med ApplicationDbContext for databaseoperasjoner.
        /// </summary>
        public OrganizationController(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Viser liste over alle organisasjoner med tilhørende brukere.
        /// Sortert alfabetisk etter navn. Kun for Admin og Registrar, siden listen viser medlemmer i alle organisasjoner.
        /// </summary>
        [Authorize(Roles = "Admin,Registrar")]
        public async Task<IActionResult> Index()
        {
            var organizations = await _context.Organizations
                .Include(o => o.Users)
                .OrderBy(o => o.Name)
                .ToListAsync();
            return View(organizations);
        }

        /// <summary>
        /// Viser detaljvisning av en spesifikk organisasjon inkludert alle tilhørende brukere.
        /// Returnerer NotFound hvis organisasjonen ikke finnes, og Forbid hvis brukeren verken er
        /// Admin/Registrar eller medlem av organisasjonen.
        /// </summary>
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var organization = await _context.Organizations
                .Include(o => o.Users)
                .FirstOrDefaultAsync(m => m.Id == id);
            
            if (organization == null)
            {
                return NotFound();
            }

            if (!IsAdminOrRegistrar() && !await IsMemberOfOrganizationAsync(organization.Id))
            {
                return Forbid();
            }

            return View(organization);
        }

        /// <summary>
        /// Viser skjema for å opprette ny organisasjon.
        /// </summary>
        [Authorize(Roles = "Admin,Registrar")]
        public IActionResult Create()
        {
            return View();
        }

        /// <summary>
        /// Oppretter en ny organisasjon basert på skjemadata.
        /// Validerer modellen og viser feilmeldinger hvis validering feiler.
        /// Ved suksess: redirecter til Index med suksessmelding.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin,Registrar")]
        public async Task<IActionResult> Create([Bind("Name,Description")] Organization organization)
        {
            if (ModelState.IsValid)
            {
                _context.Add(organization);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Organization '{organization.Name}' created successfully.";
                return RedirectToAction(nameof(Index));
            }
            return View(organization);
        }

        /// <summary>
        /// Viser skjema for redigering av eksisterende organisasjon.
        /// Returnerer NotFound hvis organisasjonen ikke finnes, og Forbid hvis en OrganizationManager
        /// prøver å redigere en annen organisasjon enn sin egen.
        /// </summary>
        [Authorize(Roles = "Admin,Registrar,OrganizationManager")]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var organization = await _context.Organizations.FindAsync(id);
            if (organization == null)
            {
                return NotFound();
            }

            if (!await CanEditOrganizationAsync(organization.Id))
            {
                return Forbid();
            }

            return View(organization);
        }

        /// <summary>
        /// Oppdaterer navn og beskrivelse på en eksisterende organisasjon.
        /// Henter organisasjonen fra databasen og kopierer kun redigerbare felt, slik at
        /// andre felt (f.eks. CreatedAt) ikke kan overskrives via skjemaet.
        /// Returnerer Forbid hvis en OrganizationManager prøver å redigere en annen organisasjon enn sin egen.
        /// Ved suksess: redirecter til Index (Admin/Registrar) eller Details (OrganizationManager).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin,Registrar,OrganizationManager")]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Name,Description")] Organization organization)
        {
            if (id != organization.Id)
            {
                return NotFound();
            }

            if (!await CanEditOrganizationAsync(id))
            {
                return Forbid();
            }

            if (!ModelState.IsValid)
            {
                return View(organization);
            }

            var existing = await _context.Organizations.FindAsync(id);
            if (existing == null)
            {
                return NotFound();
            }

            existing.Name = organization.Name;
            existing.Description = organization.Description;
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = $"Organization '{existing.Name}' updated successfully.";
            return IsAdminOrRegistrar()
                ? RedirectToAction(nameof(Index))
                : RedirectToAction(nameof(Details), new { id });
        }

        /// <summary>
        /// Viser bekreftelsesside for sletting av organisasjon.
        /// Inkluderer organisasjonens brukere i visningen for å vise konsekvenser av sletting.
        /// Returnerer NotFound hvis organisasjonen ikke finnes.
        /// </summary>
        [Authorize(Roles = "Admin,Registrar")]
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var organization = await _context.Organizations
                .Include(o => o.Users)
                .FirstOrDefaultAsync(m => m.Id == id);
            
            if (organization == null)
            {
                return NotFound();
            }

            return View(organization);
        }

        /// <summary>
        /// Sletter organisasjonen permanent fra databasen.
        /// Brukere som tilhører organisasjonen får OrganizationId satt til null (via DeleteBehavior.SetNull).
        /// Ved suksess: redirecter til Index med suksessmelding.
        /// </summary>
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin,Registrar")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var organization = await _context.Organizations.FindAsync(id);
            if (organization != null)
            {
                _context.Organizations.Remove(organization);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Organization '{organization.Name}' deleted successfully.";
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Viser liste over rapporter fra medlemmer av en spesifikk organisasjon.
        /// Har kompleks tilgangskontroll: Admin og Registrar kan se alle organisasjonsrapporter,
        /// OrganizationManager kan kun se rapporter fra sin egen organisasjon,
        /// og vanlige brukere kan se rapporter fra sin egen organisasjon.
        /// Støtter sortering (id, CreatedAt, Sender, OrganizationName, ObstacleType, Status)
        /// og søkefunksjonalitet. Returnerer Forbid hvis brukeren ikke har tilgang.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Reports(int? id, string sortBy = "CreatedAt", string sortOrder = "desc", string search = "")
        {
            if (id == null)
            {
                return NotFound();
            }

            var organization = await _context.Organizations
                .FirstOrDefaultAsync(m => m.Id == id);
            
            if (organization == null)
            {
                return NotFound();
            }

            // Sjekk at bruker er autorisert til å se rapporter for denne organisasjonen
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
            
            bool hasAccess = false;
            if (user != null)
            {
                // Admin and Registerfører kan se alle organisasjonsrapporter
                if (User.IsInRole("Admin") || User.IsInRole("Registrar"))
                {
                    hasAccess = true;
                }
                // OrganizationManager ser sine egen organisasjons rapporter
                else if (User.IsInRole("OrganizationManager") && user.OrganizationId == id)
                {
                    hasAccess = true;
                }
                // Brukere ser sine egen organisasjons rapporter
                else if (user.OrganizationId == id)
                {
                    hasAccess = true;
                }
            }

            if (!hasAccess)
            {
                return Forbid();
            }

            // Henter bruker-IDer for medlemmer av organisasjonen
            var organizationUserIds = await _context.Users
                .Where(u => u.OrganizationId == id)
                .Select(u => u.Id)
                .ToListAsync();

            // Lager spørring for rapporter fra disse brukerne
            var query = from r in _context.Reports
                        where r.UserId != null && organizationUserIds.Contains(r.UserId)
                        join u in _context.Users on r.UserId equals u.Id into userJoin
                        from u in userJoin.DefaultIfEmpty()
                        join o in _context.Organizations on u.OrganizationId equals o.Id into orgJoin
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

            // Sortering
            query = sortBy.ToLower() switch
            {
                "id" => sortOrder == "asc" ? query.OrderBy(r => r.Id) : query.OrderByDescending(r => r.Id),
                "createdat" => sortOrder == "asc" ? query.OrderBy(r => r.CreatedAt) : query.OrderByDescending(r => r.CreatedAt),
                "sender" => sortOrder == "asc" ? query.OrderBy(r => r.Sender) : query.OrderByDescending(r => r.Sender),
                "organizationname" => sortOrder == "asc" ? query.OrderBy(r => r.OrganizationName ?? "") : query.OrderByDescending(r => r.OrganizationName ?? ""),
                "obstacletype" => sortOrder == "asc" ? query.OrderBy(r => r.ObstacleType ?? "") : query.OrderByDescending(r => r.ObstacleType ?? ""),
                "status" => sortOrder == "asc" ? query.OrderBy(r => r.Status) : query.OrderByDescending(r => r.Status),
                _ => query.OrderByDescending(r => r.CreatedAt)
            };

            var items = await query.ToListAsync();

            // Søkefunksjonalitet
            if (!string.IsNullOrWhiteSpace(search))
            {
                var searchLower = search.ToLowerInvariant();
                items = items.Where(r =>
                    r.Id.ToString().Contains(searchLower) ||
                    (r.Sender ?? string.Empty).ToLowerInvariant().Contains(searchLower) ||
                    (r.OrganizationName ?? string.Empty).ToLowerInvariant().Contains(searchLower) ||
                    ((r.ObstacleType ?? string.Empty).ToLowerInvariant().Contains(searchLower)) ||
                    r.CreatedAt.ToString("MMM dd, yyyy").ToLowerInvariant().Contains(searchLower) ||
                    ((r.Status ?? string.Empty).ToLowerInvariant().Contains(searchLower))
                ).ToList();
            }

            ViewBag.Organization = organization;
            ViewBag.SortBy = sortBy;
            ViewBag.SortOrder = sortOrder;
            ViewBag.Search = search;

            return View(items);
        }

        private bool IsAdminOrRegistrar()
        {
            return User.IsInRole("Admin") || User.IsInRole("Registrar");
        }

        /// <summary>
        /// Sjekker om den innloggede brukeren er medlem av organisasjonen.
        /// </summary>
        private async Task<bool> IsMemberOfOrganizationAsync(int organizationId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return false;
            }

            return await _context.Users.AnyAsync(u => u.Id == userId && u.OrganizationId == organizationId);
        }

        /// <summary>
        /// Admin og Registrar kan redigere alle organisasjoner; en OrganizationManager kun sin egen.
        /// </summary>
        private async Task<bool> CanEditOrganizationAsync(int organizationId)
        {
            if (IsAdminOrRegistrar())
            {
                return true;
            }

            return User.IsInRole("OrganizationManager") && await IsMemberOfOrganizationAsync(organizationId);
        }
    }
}

