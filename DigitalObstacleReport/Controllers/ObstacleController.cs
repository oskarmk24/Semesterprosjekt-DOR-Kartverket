using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DigitalObstacleReport.Data;
using DigitalObstacleReport.Models;
using Microsoft.AspNetCore.Authorization; // Autorisasjon for å kreve innlogging
using System.Security.Claims; // Gir tilgang til brukerens Claims (f.eks. NameIdentifier)

namespace DigitalObstacleReport.Controllers
{
    /// <summary>
    /// Controller som håndterer registrering og administrasjon av hinderrapporter.
    /// Støtter opprettelse av nye rapporter, lagring som utkast som vi har kallt drafts, redigering av utkast,
    /// og API-endepunkter for kartvisning av godkjente hinder.
    /// </summary>
    [Authorize]
    public class ObstacleController : Controller
    {
        // Database context for å lagre og hente rapporter fra databasen
        private readonly ApplicationDbContext _dbContext;
        private readonly ILogger<ObstacleController> _logger;

        /// <summary>ViewData-nøkkel som setter DataForm-siden i skrivebeskyttet kartmodus.</summary>
        public const string ReadOnlyMapKey = "ReadOnlyMap";

        /// <summary>
        /// Initialiserer controlleren med ApplicationDbContext for databaseoperasjoner og en logger for feil.
        /// </summary>
        public ObstacleController(ApplicationDbContext dbContext, ILogger<ObstacleController> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }

        /// <summary>
        /// Viser skjemaet for å registrere et nytt hinder eller redigere et eksisterende utkast.
        /// Hvis id-parameteren er satt, lastes eksisterende draft-data inn i skjemaet.
        /// </summary>
        [HttpGet]
        public ActionResult DataForm(int? id = null)
        {
            if (id.HasValue)
            {
                ViewBag.DraftId = id.Value;
            }
            return View();
        }

        /// <summary>
        /// Viser kartet over godkjente hinder uten mulighet til å plassere punkter.
        /// Bruker samme side som registreringsskjemaet, men i skrivebeskyttet modus.
        /// </summary>
        [HttpGet]
        public IActionResult Map()
        {
            ViewData[ReadOnlyMapKey] = true;
            return View(nameof(DataForm));
        }

        /// <summary>
        /// Tar imot skjema-data (POST) og lagrer som ny rapport eller oppdaterer eksisterende draft.
        /// Støtter to handlinger: "submit" (full innsending med validering) og "draft" (lagre utkast med minimal validering).
        /// Hvis id-parameteren er satt, oppdateres eksisterende draft i stedet for å opprette ny.
        /// For full innsending valideres alle felt; for drafts kreves kun lokasjon.
        /// Ved suksess: redirecter til Overview (submit) eller Drafts (draft).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DataForm(ObstacleData obstacleData, string action = "submit", int? id = null)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Forbid();
            }

            bool isDraft = action == "draft";
            
            // For drafts: fjern valideringsfeil for høyde og beskrivelse. Typen valideres fortsatt
            // (tom er lov), slik at et utkast ikke kan lagre en type utenfor kategoriene.
            if (isDraft)
            {
                ModelState.Remove(nameof(ObstacleData.ObstacleHeight));
                ModelState.Remove(nameof(ObstacleData.ObstacleDescription));
                
                // Lokasjon er påkrevd også for drafts
                if (string.IsNullOrWhiteSpace(obstacleData.ObstacleLocation))
                {
                    ModelState.AddModelError(nameof(ObstacleData.ObstacleLocation), "Map position is required.");
                }

                if (!ModelState.IsValid)
                {
                    if (id.HasValue) ViewBag.DraftId = id.Value;
                    return View(obstacleData);
                }
            }
            else
            {
                // For full innsending: valider alle felt
                if (!ModelState.IsValid)
                {
                    if (id.HasValue) ViewBag.DraftId = id.Value;
                    return View(obstacleData);
                }
            }

            try
            {
                Report? report;
                
                // Hvis id er satt, oppdater eksisterende draft
                if (id.HasValue)
                {
                    report = await _dbContext.Reports
                        .FirstOrDefaultAsync(r => r.Id == id.Value && r.UserId == userId && r.Status == ReportStatus.Draft);
                    
                    if (report == null) return NotFound();
                }
                else
                {
                    // Opprett ny rapport/draft
                    report = new Report { UserId = userId };
                    _dbContext.Reports.Add(report);
                }

                // Skjemaet sender alltid alle felt (forhåndsutfylt ved redigering av utkast),
                // så verdiene kopieres direkte, også når piloten har tømt et felt.
                ApplyFormData(report, obstacleData);
                
                report.Status = isDraft ? ReportStatus.Draft : ReportStatus.Pending;
                await _dbContext.SaveChangesAsync();
                
                if (isDraft)
                {
                    TempData["Success"] = "Draft saved successfully.";
                    return RedirectToAction(nameof(Drafts));
                }
                
                ViewBag.SavedReportId = report.Id;
                TempData["Success"] = "Report saved with ID " + report.Id;
            }
            catch (DbUpdateException ex)
            {
                // Detaljene logges på serveren; brukeren får en generell melding uten interne databasedetaljer
                _logger.LogError(ex, "Failed to save obstacle report for user {UserId}", userId);
                ModelState.AddModelError(string.Empty, "The report could not be saved. Please try again.");
                if (id.HasValue) ViewBag.DraftId = id.Value;
                return View(obstacleData);
            }

            return View("Overview", obstacleData);
        }

        /// <summary>
        /// Kopierer skjemadata til rapporten. Tomme tekstfelt lagres som null, og høyde 0 betyr "ikke oppgitt".
        /// </summary>
        private static void ApplyFormData(Report report, ObstacleData data)
        {
            report.ObstacleLocation = data.ObstacleLocation;
            report.ObstacleType = string.IsNullOrWhiteSpace(data.ObstacleType) ? null : data.ObstacleType;
            report.ObstacleHeight = data.ObstacleHeight > 0 ? Convert.ToInt32(Math.Round(data.ObstacleHeight)) : null;
            report.ObstacleDescription = string.IsNullOrWhiteSpace(data.ObstacleDescription) ? null : data.ObstacleDescription;
        }

        /// <summary>
        /// Viser liste over alle utkast (drafts) for den innloggede piloten.
        /// </summary>
        [HttpGet]
        [Authorize(Roles = "Pilot")]
        public async Task<IActionResult> Drafts()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Forbid();
            }

            var drafts = await _dbContext.Reports
                .Where(r => r.UserId == userId && r.Status == ReportStatus.Draft)
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            return View(drafts);
        }

        /// <summary>
        /// Åpner skjemaet for redigering av et eksisterende utkast.
        /// Returnerer NotFound hvis utkastet ikke finnes eller ikke tilhører brukeren.
        /// </summary>
        [HttpGet]
        [Authorize(Roles = "Pilot")]
        public async Task<IActionResult> EditDraft(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Forbid();
            }

            var draft = await _dbContext.Reports
                .FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId && r.Status == ReportStatus.Draft);
            
            if (draft == null)
            {
                return NotFound();
            }

            // Konverter Report til ObstacleData
            var obstacleData = new ObstacleData
            {
                ObstacleType = draft.ObstacleType ?? "",
                ObstacleHeight = draft.ObstacleHeight ?? 0,
                ObstacleDescription = draft.ObstacleDescription ?? "",
                ObstacleLocation = draft.ObstacleLocation ?? ""
            };

            ViewBag.DraftId = id;
            return View("DataForm", obstacleData);
        }

        /// <summary>
        /// API-endepunkt som returnerer kun godkjente rapporter for offentlig kartvisning.
        /// Returnerer JSON med Id, Type, Height og Location for rapporter med status "Approved".
        /// Tillater anonym tilgang via [AllowAnonymous] for offentlig visning.
        /// </summary>
        [HttpGet]
        [Route("/api/obstacles/approved")]
        [AllowAnonymous]
        public async Task<IActionResult> GetApprovedObstacles()
        {
            var approvedReports = await _dbContext.Reports
                .Where(r => r.Status == ReportStatus.Approved && !string.IsNullOrEmpty(r.ObstacleLocation))
                .Select(r => new
                {
                    Id = r.Id,
                    Type = r.ObstacleType ?? "Unknown",
                    Height = r.ObstacleHeight,
                    Location = r.ObstacleLocation
                })
                .ToListAsync();
            
            return Ok(approvedReports);
        }
    }
}
