using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using DigitalObstacleReport.Data;
using DigitalObstacleReport.Models;

namespace DigitalObstacleReport.Controllers
{
	/// <summary>
	/// Controller for piloter (Pilot-rolle).
	/// Gir dashboard med oversikt over egne rapporter, utkast, notifikasjoner og systemstatus.
	/// Støtter visning og administrasjon av pilotens egne rapporter med sortering og søk.
	/// </summary>
	[Authorize(Roles = "Pilot")]
	public class PilotController : Controller
	{
		private readonly ApplicationDbContext _db;

		/// <summary>
		/// Initialiserer controlleren med ApplicationDbContext for databaseoperasjoner.
		/// </summary>
		public PilotController(ApplicationDbContext db)
		{
			_db = db;
		}

		/// <summary>
		/// Viser dashboard for piloten med oversikt over egne rapporter, utkast og notifikasjoner.
		/// Beregner og viser:
		/// - Totalt antall rapporter
		/// - Antall utkast (Draft)
		/// - Antall innsendte rapporter (ikke-utkast)
		/// - Systemstatus (databaseforbindelse)
		/// - Ulesste notifikasjoner (maks 10, sortert etter nyeste først)
		/// Returnerer Forbid hvis brukeren ikke har gyldig userId.
		/// </summary>
		[HttpGet]
		public async Task<IActionResult> Index()
		{
			var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
			if (string.IsNullOrEmpty(userId))
			{
				return Forbid();
			}

			// Get count of user's reports
			var myReportsCount = await _db.Reports
				.Where(r => r.UserId == userId)
				.CountAsync();
			ViewBag.MyReportsCount = myReportsCount;

			// Get count of user's drafts
			var myDraftsCount = await _db.Reports
				.Where(r => r.UserId == userId && r.Status == ReportStatus.Draft)
				.CountAsync();
			ViewBag.MyDraftsCount = myDraftsCount;

			// Get count of submitted reports (non-drafts)
			var submittedCount = await _db.Reports
				.Where(r => r.UserId == userId && r.Status != ReportStatus.Draft)
				.CountAsync();
			ViewBag.SubmittedReportsCount = submittedCount;

			// Check system status (database connectivity)
			bool isSystemHealthy = false;
			try
			{
				isSystemHealthy = await _db.Database.CanConnectAsync();
			}
			catch
			{
				isSystemHealthy = false;
			}

			ViewBag.SystemStatus = isSystemHealthy ? "Active" : "Degraded";
			ViewBag.SystemStatusColor = isSystemHealthy ? "green" : "red";

			// Get unread notifications
			var unreadNotifications = await _db.Notifications
				.Where(n => n.UserId == userId && !n.IsRead)
				.OrderByDescending(n => n.CreatedAt)
				.Take(10)
				.ToListAsync();
			ViewBag.UnreadNotifications = unreadNotifications;
			ViewBag.UnreadNotificationsCount = unreadNotifications.Count;

			return View();
		}

		/// <summary>
		/// Viser liste over pilotens egne rapporter med sortering og søkefunksjonalitet.
		/// Filtrerer automatisk på den innloggede pilotens userId.
		/// Støtter sortering etter: id, CreatedAt, ObstacleType, Status (standard: CreatedAt desc).
		/// Støtter søk i: Id, ObstacleType, CreatedAt (dato), Status.
		/// Returnerer Forbid hvis brukeren ikke har gyldig userId.
		/// </summary>
		[HttpGet]
		public async Task<IActionResult> MyReports(string sortBy = "CreatedAt", string sortOrder = "desc", string search = "")
		{
			var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
			if (string.IsNullOrEmpty(userId))
			{
				return Forbid();
			}

			// Sortering skjer i databasen, fritekstsøket i minnet (se ReportListQueries)
			var items = (await _db.Reports.Where(r => r.UserId == userId)
				.ToListItems(_db)
				.SortBy(sortBy, sortOrder)
				.ToListAsync())
				.Search(search);

			// Pass sorting info to view
			ViewBag.SortBy = sortBy;
			ViewBag.SortOrder = sortOrder;
			ViewBag.Search = search;

			return View(items);
		}

		/// <summary>
		/// Marker en spesifikk notifikasjon som lest for den innloggede piloten.
		/// Sjekker at notifikasjonen tilhører piloten før den markeres som lest.
		/// Oppdaterer IsRead til true og setter ReadAt til nåværende tid (UTC).
		/// Redirecter tilbake til Index etter oppdatering.
		/// Returnerer Forbid hvis brukeren ikke har gyldig userId.
		/// </summary>
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> MarkNotificationAsRead(int id)
		{
			var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
			if (string.IsNullOrEmpty(userId))
			{
				return Forbid();
			}

			var notification = await _db.Notifications
				.FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);

			if (notification != null && !notification.IsRead)
			{
				notification.IsRead = true;
				notification.ReadAt = DateTime.UtcNow;
				await _db.SaveChangesAsync();
			}

			return RedirectToAction(nameof(Index));
		}

		/// <summary>
		/// Marker alle uleste notifikasjoner som lest for den innloggede piloten.
		/// Oppdaterer alle notifikasjoner hvor IsRead er false til true og setter ReadAt til nåværende tid (UTC).
		/// Redirecter tilbake til Index etter oppdatering.
		/// Returnerer Forbid hvis brukeren ikke har gyldig userId.
		/// </summary>
		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> MarkAllNotificationsAsRead()
		{
			var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
			if (string.IsNullOrEmpty(userId))
			{
				return Forbid();
			}

			var unreadNotifications = await _db.Notifications
				.Where(n => n.UserId == userId && !n.IsRead)
				.ToListAsync();

			foreach (var notification in unreadNotifications)
			{
				notification.IsRead = true;
				notification.ReadAt = DateTime.UtcNow;
			}

			await _db.SaveChangesAsync();
			return RedirectToAction(nameof(Index));
		}
	}
}
