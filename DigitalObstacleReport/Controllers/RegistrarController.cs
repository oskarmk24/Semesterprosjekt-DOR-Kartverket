using System.Collections.Generic;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DigitalObstacleReport.Data;
using DigitalObstacleReport.Models;

namespace DigitalObstacleReport.Controllers
{
	/// <summary>
	/// Controller for registerførere (Registrar-rolle).
	/// Gir dashboard med oversikt over rapporter og tilgang til ventende rapporter med sortering og søk.
	/// Viser statistikk over totale rapporter, ventende rapporter og egne tildelte saker.
	/// Krever Registrar-rolle.
	/// </summary>
	[Authorize(Roles = "Registrar")]
	public class RegistrarController : Controller
	{
		private readonly ApplicationDbContext _db;

		/// <summary>
		/// Initialiserer controlleren med ApplicationDbContext for databaseoperasjoner.
		/// </summary>
		public RegistrarController(ApplicationDbContext db)
		{
			_db = db;
		}

		/// <summary>
		/// Viser dashboard for registerføreren med statistikk og oversikt over tildelte saker.
		/// Beregner og viser:
		/// - Totalt antall rapporter i systemet
		/// - Antall ventende rapporter (Pending)
		/// - De 5 nyeste tildelte sakene til den innloggede registerføreren (sortert etter opprettelsesdato)
		/// - Systemstatus (databaseforbindelse)
		/// </summary>
		[HttpGet]
		public async Task<IActionResult> Index()
		{
			// Hent totalt antall rapporter for visning i dashboard
			// Utkast er ikke sendt inn og telles ikke med
			var reportCount = await _db.Reports.CountAsync(r => r.Status != ReportStatus.Draft);
			ViewBag.ReportCount = reportCount;

			// Hent antall ventende rapporter (effektiv tell-spørring)
			var pendingCount = await _db.Reports.CountAsync(r => r.Status == ReportStatus.Pending);
			ViewBag.PendingReportsCount = pendingCount;
			
			// Hent de 5 nyeste sakene tildelt den innloggede registerføreren
			var registrarId = User.FindFirstValue(ClaimTypes.NameIdentifier);
			List<Report> myCases = new();
			if (!string.IsNullOrEmpty(registrarId))
			{
				myCases = await _db.Reports
					.Where(r => r.AssignedRegistrarId == registrarId && r.Status == ReportStatus.Pending)
					.OrderByDescending(r => r.CreatedAt)
					.Take(5)
					.ToListAsync();
			}
			ViewBag.MyAssignedReports = myCases;
			
			// Sjekk systemstatus ved å teste databaseforbindelse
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
			
			return View();
		}

		/// <summary>
		/// Viser liste over alle ventende rapporter (Pending) med sortering og søkefunksjonalitet.
		/// Inkluderer informasjon om avsender og organisasjon via joins.
		/// Støtter sortering etter: id, CreatedAt, Sender, OrganizationName, ObstacleType, Status (standard: CreatedAt desc).
		/// Støtter søk i: Id, Sender, OrganizationName, ObstacleType, CreatedAt (dato), Status.
		/// Søkefilteret anvendes i minnet for å unngå EF Core oversettelsesproblemer med komplekse strengoperasjoner.
		/// </summary>
		[HttpGet]
		public async Task<IActionResult> Pending(string sortBy = "CreatedAt", string sortOrder = "desc", string search = "")
		{
			// Sortering skjer i databasen, fritekstsøket i minnet (se ReportListQueries)
			var items = (await _db.Reports.Where(r => r.Status == ReportStatus.Pending)
				.ToListItems(_db)
				.SortBy(sortBy, sortOrder)
				.ToListAsync())
				.Search(search);

			// Passer parametere til view
			ViewBag.SortBy = sortBy;
			ViewBag.SortOrder = sortOrder;
			ViewBag.Search = search;

			return View(items);
		}
	}
}
