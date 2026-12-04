using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using DigitalObstacleReport.Controllers;
using Xunit;

namespace DigitalObstacleReport.Tests
{
    public class ApiSurfaceTests
    {
        // Denne testen låser hvilke JSON-endepunkter applikasjonen eksponerer under /api.
        // Hva: sikrer at det eneste /api-endepunktet er listen over godkjente hinder til kartet.
        // Hvorfor: /api/reports og /api/obstacles returnerte tidligere alle rapporter (inkludert andres utkast,
        //          avslagsbegrunnelser og bruker-IDer) til enhver innlogget bruker.
        // Hvordan: finn alle actions med en rute som starter med /api via refleksjon, og sammenlign med forventet liste.
        [Fact]
        public void OnlyApprovedObstaclesAreExposedUnderApi()
        {
            var apiRoutes = typeof(HomeController).Assembly
                .GetTypes()
                .Where(t => typeof(Controller).IsAssignableFrom(t) && !t.IsAbstract)
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .SelectMany(m => m.GetCustomAttributes<Attribute>().OfType<IRouteTemplateProvider>())
                .Select(r => r.Template)
                .Where(t => t != null && t.TrimStart('/').StartsWith("api", StringComparison.OrdinalIgnoreCase))
                .ToList();

            Assert.Equal(new[] { "/api/obstacles/approved" }, apiRoutes);
        }

        // Denne testen sikrer at det offentlige kartendepunktet kun returnerer godkjente hinder anonymt.
        // Hva: verifiserer at GetApprovedObstacles er det eneste endepunktet med [AllowAnonymous] i ObstacleController.
        // Hvorfor: anonym tilgang skal ikke spre seg til endepunkter som returnerer ubehandlede rapporter.
        // Hvordan: les [AllowAnonymous]-attributter via refleksjon.
        [Fact]
        public void OnlyGetApprovedObstaclesAllowsAnonymousAccess()
        {
            var anonymousActions = typeof(ObstacleController)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null)
                .Select(m => m.Name)
                .ToList();

            Assert.Equal(new[] { nameof(ObstacleController.GetApprovedObstacles) }, anonymousActions);
        }
    }
}
